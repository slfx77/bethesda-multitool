using System.Buffers.Binary;
using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Formats.Audio;
using BethesdaMultitool.Core.Media.Audio.Dialogue;
using BethesdaMultitool.Core.Utils;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.AssetBrowse;

/// <summary>
///     Opt-in (<c>RUN_BUCKET_B=1</c>) checks that the New Vegas PlayStation 3 retail disc's sounds reach the player
///     through Explore &gt; Assets and the Dialogue tab's voice index. Its voice lines (<c>.adp</c>) and effects
///     (<c>.wav</c>) are RIFF WAVE in IMA ADPCM and decode through FFmpeg (<see cref="ImaAdpcmWave" />), cut to the
///     frames their fact chunk states; its MP3 music reaches the player as stored.
/// </summary>
/// <remarks>
///     Measured December 14, 2026 from the archives of <c>PS3_GAME\USRDIR\DATA</c> read directly: 52,646 distinct voice
///     line paths (VOICES1 20,695, VOICES2 20,624, VOICES3 11,327; VOICES4's 274 lines and lips are byte-identical copies
///     of VOICES1 entries), 52,032 mono and 614 stereo, every one at 48,000 Hz; 6,417 effects in SOUND.BSA (5,311 mono,
///     1,106 stereo), 315 of them with one block stored after the RIFF's end; 96 MP3s in SOUND.BSA and 154 loose under
///     MUSIC. Every sound has a fact chunk no larger than its blocks decode to. 52,585 lip paths, 52,583 of them beside a
///     voice line. The frames and peaks below are an independent IMA ADPCM decoder's, cut to the fact frames; FFmpeg
///     decoded every sampled sound to the same samples with no error.
/// </remarks>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class NewVegasPs3AudioRetailTests
{
    private const string Sound = "FALLOUT - SOUND.BSA";
    private const string Voices1 = "FALLOUT - VOICES1.BSA";
    private const string Voices2 = "FALLOUT - VOICES2.BSA";
    private const string Voices3 = "FALLOUT - VOICES3.BSA";
    private const string Voices4 = "FALLOUT - VOICES4.BSA";
    private const string MorganBlake = "sound/voice/falloutnv.esm/femaleadult04/ves34vault_greeting_0015a207_1.adp";
    private const string KnifeFlesh = "sound/fx/fx/melee/knife/flesh/fx_melee_knife_flesh_07.wav";

    private static readonly AssetExtractionOptions Options = new(null, false, false, null, false, false,
        null, false, false, false, null, false, null, 0, null);

    /// <summary>
    ///     Opened as Explore opens the data folder, every voice line and effect is a sound the player is offered whose
    ///     IMA ADPCM layout reads, handed over as stored by the synchronous route; every MP3 is handed over as stored.
    /// </summary>
    /// <returns>A task that completes when every sound was checked.</returns>
    [Fact]
    public async Task EverySoundOfTheDataFolderIsOfferedInAFormItsRouteTakes()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var token = TestContext.Current.CancellationToken;
        await using var source = OpenDataFolder(token);

        var counts = new Dictionary<string, int>(StringComparer.Ordinal);
        var problems = new List<string>();
        foreach (var node in Descendants(source.Session.Root).Where(node => node.Kind == AssetNodeKind.Audio))
        {
            token.ThrowIfCancellationRequested();
            var extension = Path.GetExtension(node.Name).ToLowerInvariant();
            if (extension is not (".adp" or ".wav" or ".mp3"))
            {
                continue;
            }

            if (!AssetAudioSource.CanPlay(node))
            {
                problems.Add($"{node.VirtualPath}: not offered to the player");
                continue;
            }

            var stored = Assert.IsType<byte[]>(source.Session.FileSystem.TryReadAllBytes(node.VirtualPath));
            if (AssetAudioSource.TryLoad(source.Session, node, token) is not { SampleRate: 0 } sound ||
                !sound.Riff.AsSpan().SequenceEqual(stored))
            {
                problems.Add($"{node.VirtualPath}: not handed over as stored");
                continue;
            }

            if (extension == ".mp3")
            {
                Add(counts, ".mp3");
                continue;
            }

            ImaAdpcmWave.Layout layout;
            try
            {
                layout = ImaAdpcmWave.Read(stored, node.Name);
            }
            catch (InvalidDataException e)
            {
                problems.Add($"{node.VirtualPath}: {e.Message}");
                continue;
            }

            Add(counts, $"{extension} {layout.Channels} ch");
            if (extension == ".adp" && layout.SampleRate != 48_000)
            {
                problems.Add($"{node.VirtualPath}: a voice line at {layout.SampleRate} Hz");
            }

            if (layout.FactFrames is not { } fact || fact > layout.DecodedFrames)
            {
                problems.Add($"{node.VirtualPath}: fact {layout.FactFrames} against {layout.DecodedFrames} frames");
            }

            if (layout.TrailingBytes > 0)
            {
                Add(counts, $"{extension} bytes after the RIFF");
            }
        }

        Assert.True(problems.Count == 0, string.Join(Environment.NewLine, problems.Take(20)));
        Assert.Equal(new Dictionary<string, int>
        {
            [".adp 1 ch"] = 52_032,
            [".adp 2 ch"] = 614,
            [".wav 1 ch"] = 5_311,
            [".wav 2 ch"] = 1_106,
            [".wav bytes after the RIFF"] = 315,
            [".mp3"] = 250
        }, counts);
    }

    /// <summary>
    ///     A mono and a stereo voice line and a stereo loop and a mono effect decode to the frames their fact chunk
    ///     states and to the reference decoder's peak. The stereo voice line's blocks decode to 2 frames more than its
    ///     fact, the knife's to 7 more, and the loop carries a block after its RIFF.
    /// </summary>
    /// <param name="archive">The archive in the data folder.</param>
    /// <param name="member">The member's path in the archive.</param>
    /// <param name="sampleRate">The decoded sample rate.</param>
    /// <param name="channels">The decoded channel count.</param>
    /// <param name="frames">The fact frames.</param>
    /// <param name="peak">The largest absolute sample of those frames.</param>
    /// <returns>A task that completes when the member was decoded.</returns>
    [Theory]
    [InlineData(Voices1, MorganBlake, 48_000, 1, 203_068, 30_599)]
    [InlineData(Voices2, "sound/voice/falloutnv.esm/maleadult01default/vending_vendingbrotherhood_00161264_2.adp",
        48_000, 2, 412_024, 29_517)]
    [InlineData(Sound, "sound/fx/amb/vault_11/amb_vault_11_lp.wav", 32_000, 2, 337_644, 15_725)]
    [InlineData(Sound, KnifeFlesh, 48_000, 1, 33_370, 22_210)]
    public async Task SelectedVoiceLinesAndEffectsDecodeToMeasuredPcm(string archive, string member, int sampleRate,
        int channels, int frames, int peak)
    {
        ArgumentNullException.ThrowIfNull(member);
        BucketBTestGuard.SkipUnlessEnabled();
        var path = ArchivePath(archive);
        Assert.SkipWhen(path is null, RealAssetPaths.SkipMessage($"New Vegas PS3 {archive}"));
        Assert.SkipUnless(FfmpegLocator.IsAvailable, "FFmpeg is required to decode IMA ADPCM.");
        var token = TestContext.Current.CancellationToken;
        using var session = AssetBrowseSession.OpenArchive(path!, sniffContent: true, cancellationToken: token);
        var node = Find(session.Root, member);

        Assert.Equal(AssetNodeKind.Audio, node.Kind);
        Assert.True(AssetAudioSource.CanPlay(node));
        var audio = Assert.IsType<PlayableAudio>(await AssetAudioSource.LoadAsync(session, node, token));
        Assert.Equal((sampleRate, channels, 16, frames),
            (audio.SampleRate, audio.Channels, audio.BitsPerSample, audio.FrameCount));
        var wave = RiffWaveFile.Parse(audio.Riff, node.Name);
        Assert.Equal(frames * channels * 2, wave.DataLength);
        Assert.Equal(peak, PcmPeak(audio.Riff.AsSpan(PlayableAudio.WavHeaderBytes)));
    }

    /// <summary>
    ///     Every 250th voice line and effect of each archive, in path order, plays at its stored rate and channels for
    ///     its fact frames: 240 sounds, 213 of them cut short of their last block's frames, 7 stereo, three with a block
    ///     after the RIFF, 45,306,751 frames in all.
    /// </summary>
    /// <returns>A task that completes when every sampled sound was decoded.</returns>
    [Fact]
    public async Task SampledVoiceLinesAndEffectsDecodeToTheirFactFrames()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        Assert.SkipUnless(FfmpegLocator.IsAvailable, "FFmpeg is required to decode IMA ADPCM.");
        var token = TestContext.Current.CancellationToken;
        var sampled = new Dictionary<string, int>(StringComparer.Ordinal);
        var (cut, stereo, trailing, total) = (0, 0, 0, 0L);
        foreach (var archive in new[] { Sound, Voices1, Voices2, Voices3, Voices4 })
        {
            var path = ArchivePath(archive);
            Assert.SkipWhen(path is null, RealAssetPaths.SkipMessage($"New Vegas PS3 {archive}"));
            using var session = AssetBrowseSession.OpenArchive(path!, sniffContent: true, cancellationToken: token);
            var members = Descendants(session.Root)
                .Where(node => node.Children.Count == 0 && IsImaSound(node.Name))
                .OrderBy(node => Key(node.VirtualPath), StringComparer.Ordinal)
                .Where((_, index) => index % 250 == 0)
                .ToList();
            sampled[archive] = members.Count;
            foreach (var node in members)
            {
                var stored = AssetSelectionExtraction.ReadSelected(session.FileSystem, node);
                var layout = ImaAdpcmWave.Read(stored, node.Name);
                var audio = Assert.IsType<PlayableAudio>(await AssetAudioSource.LoadAsync(session, node, token));
                Assert.Equal((layout.SampleRate, layout.Channels, 16, layout.FactFrames),
                    (audio.SampleRate, audio.Channels, audio.BitsPerSample, (long?)audio.FrameCount));
                cut += layout.Frames < layout.DecodedFrames ? 1 : 0;
                stereo += layout.Channels == 2 ? 1 : 0;
                trailing += layout.TrailingBytes > 0 ? 1 : 0;
                total += audio.FrameCount;
            }
        }

        Assert.Equal(new Dictionary<string, int>
        {
            [Sound] = 26,
            [Voices1] = 83,
            [Voices2] = 83,
            [Voices3] = 46,
            [Voices4] = 2
        }, sampled);
        Assert.Equal((213, 7, 3, 45_306_751L), (cut, stereo, trailing, total));
    }

    /// <summary>
    ///     The Dialogue tab's voice index over the data folder holds every voice line once, 52,583 of them with their lip
    ///     beside them, and finds Morgan Blake's Vault 34 greeting as one line with its lip.
    /// </summary>
    /// <returns>A task that completes when the index was checked.</returns>
    [Fact]
    public async Task TheVoiceIndexHoldsEveryLineWithItsLip()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var token = TestContext.Current.CancellationToken;
        await using var source = OpenDataFolder(token);

        var index = DialogueAudioIndex.Create(source.Session.FileSystem.EnumerateFiles("sound/voice/"), token);
        var entries = index.Entries.ToList();
        Assert.Equal(52_646, entries.Count);
        Assert.All(entries, entry => Assert.EndsWith(".adp", entry.Audio.Path, StringComparison.OrdinalIgnoreCase));
        Assert.Equal(52_583, entries.Count(entry => entry.LipCompanions.Count > 0));
        Assert.Equal("falloutnv.esm", Assert.Single(index.Plugins).ToLowerInvariant());

        var resolution = index.Resolve(new DialogueAudioIdentity("FalloutNV.esm", 0x0015A207, 1));
        Assert.Equal(DialogueAudioMatchState.Resolved, resolution.State);
        var line = Assert.Single(resolution.Candidates);
        Assert.Equal(MorganBlake, Key(line.Audio.Path));
        Assert.Equal(Path.ChangeExtension(MorganBlake, ".lip"), Key(Assert.Single(line.LipCompanions).Path));
    }

    /// <summary>
    ///     Exported as WAV from the data folder, a voice line and an effect are written as 16-bit PCM for their fact
    ///     frames: the knife's blocks hold 7 frames more than its fact states, and the export leaves them out.
    /// </summary>
    /// <returns>A task that completes when the export was checked.</returns>
    [Fact]
    public async Task ExportedSoundsAreWrittenAsPcmForTheirFactFrames()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        Assert.SkipUnless(FfmpegLocator.IsAvailable, "FFmpeg is required to decode IMA ADPCM.");
        var token = TestContext.Current.CancellationToken;
        await using var source = OpenDataFolder(token);
        var nodes = Descendants(source.Session.Root)
            .Where(node => Key(node.VirtualPath) is MorganBlake or KnifeFlesh)
            .OrderBy(node => node.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();
        Assert.Equal(2, nodes.Count);
        var output = Directory.CreateTempSubdirectory("bmt-nv-ps3-audio-");
        try
        {
            var results = new Results();
            await AssetSelectionExtraction.RunAsync(source.Session, nodes, Options with { Audio = "wav" },
                output.FullName, false, results, _ => { }, token);

            Assert.Equal(2, results.Count);
            Assert.All(results, result => Assert.True(result.Success, result.Error));
            var files = Directory.GetFiles(output.FullName, "*", SearchOption.AllDirectories);
            Assert.Equal(2, files.Length);
            foreach (var (stem, rate, frames) in new[]
                     {
                         ("fx_melee_knife_flesh_07.wav", 48_000, 33_370),
                         ("ves34vault_greeting_0015a207_1.wav", 48_000, 203_068)
                     })
            {
                var file = Assert.Single(files, name => name.EndsWith(stem, StringComparison.OrdinalIgnoreCase));
                var wave = RiffWaveFile.Parse(await File.ReadAllBytesAsync(file, token), file);
                Assert.Equal((rate, 1, 16, frames * 2),
                    (wave.SampleRate, wave.Channels, wave.BitsPerSample, wave.DataLength));
            }
        }
        finally
        {
            output.Delete(recursive: true);
        }
    }

    /// <summary>Whether a member is a voice line or an effect, the two names the disc gives its IMA ADPCM sounds.</summary>
    private static bool IsImaSound(string name) =>
        name.EndsWith(".adp", StringComparison.OrdinalIgnoreCase) ||
        name.EndsWith(".wav", StringComparison.OrdinalIgnoreCase);

    private static void Add(Dictionary<string, int> counts, string key) =>
        counts[key] = counts.GetValueOrDefault(key) + 1;

    private static BethesdaBrowseSource OpenDataFolder(CancellationToken token)
    {
        var master = RealAssetPaths.NewVegasBuilds.Ps3Final2010();
        Assert.SkipWhen(master is null, RealAssetPaths.SkipMessage("New Vegas PS3 retail build"));
        return BethesdaBrowseSource.Open(ExploreSourcePlanner.Create(Path.GetDirectoryName(master)!, token),
            sniffContent: true, token);
    }

    private static string? ArchivePath(string archive) => RealAssetPaths.NewVegasBuilds.Ps3Final2010(archive);

    /// <summary>The order the sample is drawn in: the member path with forward slashes, lower case, ordinal.</summary>
    private static string Key(string virtualPath) => virtualPath.Replace('\\', '/').ToLowerInvariant();

    private static AssetNode Find(AssetNode root, string member)
    {
        var node = root;
        foreach (var segment in member.Split('/'))
        {
            node = Assert.Single(node.Children,
                child => child.Name.Equals(segment, StringComparison.OrdinalIgnoreCase));
        }

        return node;
    }

    private static IEnumerable<AssetNode> Descendants(AssetNode node)
    {
        foreach (var child in node.Children)
        {
            yield return child;
            foreach (var descendant in Descendants(child))
            {
                yield return descendant;
            }
        }
    }

    private static int PcmPeak(ReadOnlySpan<byte> samples)
    {
        var peak = 0;
        for (var offset = 0; offset + 1 < samples.Length; offset += 2)
        {
            peak = Math.Max(peak, Math.Abs((int)BinaryPrimitives.ReadInt16LittleEndian(samples[offset..])));
        }

        return peak;
    }

    private sealed class Results : List<AssetExportResult>, IProgress<AssetExportResult>
    {
        public void Report(AssetExportResult value) => Add(value);
    }
}
