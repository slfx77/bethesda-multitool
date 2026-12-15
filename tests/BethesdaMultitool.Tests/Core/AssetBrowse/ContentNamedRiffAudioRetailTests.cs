using System.Security.Cryptography;
using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Formats.Archives;
using BethesdaMultitool.Core.Formats.Classic;
using BethesdaMultitool.Core.Formats.Daggerfall;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Vfs;
using BethesdaMultitool.Tests.Core.Formats.BrotherhoodOfSteel;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.AssetBrowse;

/// <summary>
///     Opt-in checks (<c>RUN_BUCKET_B=1</c>) of CLASSIC-AUDIO-PLAY on the staged builds: the Van Buren prototype's
///     Sounds.grp and the Brotherhood of Steel Xbox clumps play in the Assets pane as canonical WAVs, and the 1995
///     Daggerfall demos' DSND records play from their Arena-form DAGGER.SND. Every count and hash was measured outside
///     the code by the package's Python scripts on 2026-12-14 (tools/measure_playback_pins.py, measure_vanburen_grp.py,
///     measure_bos_clumps.py, measure_dagger_snd_demos.py and their .out.txt files): the WAV hashes are of a 44-byte
///     header spelled out field by field there and the data chunk's whole frames.
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class ContentNamedRiffAudioRetailTests
{
    private const string DaggerfallPrefix = @"Builds\The Elder Scrolls II - Daggerfall (";

    /// <summary>
    ///     Sounds.grp lists 129 members; its 113 <c>.wav</c> members, as <c>resource.rht</c> names them, are PCM RIFF
    ///     WAVEs, every one of them offered and played, 42,910,266 whole frames in all; the other 16 (text: F3.sco,
    ///     MA1_PS2.pce and 14 others) are not offered. Four sounds are larger than the sniff's 4 MiB ceiling and are
    ///     asked through the prefix read (members 49, 50, 51 and 71; tools/measure_vanburen_large_members.py), the
    ///     largest MA1_A2.wav. The pins include a sound with <c>fact</c>, <c>DISP</c> and <c>LIST</c> chunks
    ///     (btnclick01.wav, member 0: a 4,616-byte file, a 2,560-byte WAV) and two with an 18-byte fmt chunk (members
    ///     127 and 128). Near misses: a whole-member sniff (the four large ones not asked) and the pass-through route
    ///     (the stored files, not these hashes).
    /// </summary>
    [Fact]
    public void VanBurenSoundsGrp_PlaysEveryPcmMemberAsItsCanonicalWave()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var root = RealAssetPaths.Classics.VanBuren();
        Assert.SkipWhen(root is null, RealAssetPaths.SkipMessage("Van Buren"));
        var path = Path.Combine(root, "data", "Sounds.grp");
        Assert.SkipWhen(!File.Exists(path), RealAssetPaths.SkipMessage(@"Van Buren's data\Sounds.grp"));
        var token = TestContext.Current.CancellationToken;
        var expected = new Dictionary<string, (int Rate, int Bits, int Channels, int Length, string Sha256)>(
            StringComparer.Ordinal)
        {
            ["btnclick01.wav"] = (22050, 16, 1, 2560,
                "ec9cc93e141e904685f12df9bcabec219bbdc7b19d9281d444b7be7d151de885"),
            ["MA1_A2.wav"] = (44100, 16, 2, 60_977_708,
                "0283cbcabd2a4b65bbb3b912b531e2ff0572e4f6399ef647a9cd5b041b177310"),
            ["MAFEYEBF.wav"] = (22050, 16, 1, 77_856,
                "e6e3f0055107eb5147c355ba10986f1170d3d62812b31803336bc2ec6d978f6a"),
            ["MAFEYEBL.wav"] = (22050, 16, 1, 68_846,
                "19062be8c79b9ba2bcce9417829500c6cde92a7b984fd631bce6fc27efed5a37")
        };

        using var session = AssetBrowseSession.OpenArchive(path, sniffContent: true, cancellationToken: token);
        var leaves = Leaves(session.Root);
        var sounds = leaves.Where(static node => node.Name.EndsWith(".wav", StringComparison.Ordinal)).ToList();

        Assert.Equal((129, 113), (leaves.Count, sounds.Count));
        Assert.All(sounds, static node => Assert.Equal((AssetNodeKind.Audio, true, true),
            (node.Kind, node.IsPlayableRiffWave, AssetAudioSource.CanPlay(node))));
        Assert.Equal(113, leaves.Count(AssetAudioSource.CanPlay));
        Assert.Equal(["AMB_WindBlowing.wav", "MA1_A1.wav", "MA1_A2.wav", "MA1_A3.wav"], sounds
            .Where(static node => node.Size > AssetTreeBuilder.MaximumSniffEntryBytes)
            .Select(static node => node.Name).Order(StringComparer.Ordinal));

        long frames = 0;
        var pinned = new Dictionary<string, (int Rate, int Bits, int Channels, int Length, string Sha256)>(
            StringComparer.Ordinal);
        foreach (var node in sounds)
        {
            var played = AssetAudioSource.TryLoad(session, node, token);
            Assert.NotNull(played);
            var audio = played.Value;
            frames += audio.FrameCount;
            if (expected.ContainsKey(node.Name))
            {
                pinned[node.Name] = (audio.SampleRate, audio.BitsPerSample, audio.Channels, audio.Riff.Length,
                    Convert.ToHexStringLower(SHA256.HashData(audio.Riff)));
            }
        }

        Assert.Equal(42_910_266, frames);
        Assert.Equal(expected, pinned);
    }

    /// <summary>
    ///     The Xbox disc's resx: 230 of its 231 <c>.clp</c> files open (movies.clp is empty), holding 21,905 sections,
    ///     3,521 of them RIFF WAVEs. Every one is listed as audio; the 3,518 with the canonical header the loader reads
    ///     at fixed offsets play, each as the section byte for byte, 58,791,424 whole frames in all, 80 of them in
    ///     global_s.clp; the three Pro Tools sections (a <c>bext</c> chunk first) are listed and not offered. Ten play at
    ///     their stored rate above 30,000 Hz, which the loader halves: the stated difference this pins. Near misses: the
    ///     extension table (all 3,521 Raw), and the generic PCM rule, which would offer the three Pro Tools sections.
    ///     The disc's streams without a RIFF header and the 1,106 entries of its voice banks are left out here;
    ///     <c>BosClumpSoundRetailTests</c> and <c>BosVoiceLineRetailTests</c> count them.
    /// </summary>
    [Fact]
    public void BosXboxClumps_PlayEverySoundWithTheLoadersHeader()
    {
        var resx = BosMeshRetailCorpus.RequireXboxResx();
        var token = TestContext.Current.CancellationToken;
        var all = BosMeshRetailCorpus.ClumpFiles(resx);
        var clumps = all.Where(BosClumpBackend.TryProbe).ToList();
        var expected = new Dictionary<string, (int Rate, int Bits, int Channels, int Length, string Sha256)>(
            StringComparer.Ordinal)
        {
            ["sfx.clp!#DDAC4926"] = (22050, 16, 1, 264_292,
                "640ba7e648e386c14ae8c9b346e66abd09167390b50b5b48ef62a67c0acb25cf"),
            ["global_s.clp!fs_jump.vag"] = (1000, 16, 1, 46,
                "a8cf99e703807d965099f44743eaad6540ea0fb5c906d30e6ee9b4405191042d")
        };

        var (leaves, audio, playable, identical, aboveThirtyKilohertz) = (0, 0, 0, 0, 0);
        long frames = 0;
        var notOffered = new List<string>();
        var perClump = new Dictionary<string, int>(StringComparer.Ordinal);
        var pinned = new Dictionary<string, (int Rate, int Bits, int Channels, int Length, string Sha256)>(
            StringComparer.Ordinal);
        foreach (var path in clumps)
        {
            var clump = Path.GetRelativePath(resx, path).Replace('\\', '/');
            using var session = AssetBrowseSession.OpenArchive(path, sniffContent: true, cancellationToken: token);
            foreach (var node in Leaves(session.Root))
            {
                leaves++;
                if (node.Kind != AssetNodeKind.Audio || node.IsClumpSound)
                {
                    continue;
                }

                audio++;
                var key = clump + "!" + node.Name;
                if (!AssetAudioSource.CanPlay(node))
                {
                    Assert.Null(AssetAudioSource.TryLoad(session, node, token));
                    notOffered.Add(key);
                    continue;
                }

                playable++;
                perClump[clump] = perClump.GetValueOrDefault(clump) + 1;
                var played = AssetAudioSource.TryLoad(session, node, token);
                Assert.NotNull(played);
                var sound = played.Value;
                var stored = session.FileSystem.TryReadAllBytes(node.VirtualPath);
                Assert.NotNull(stored);
                frames += sound.FrameCount;
                aboveThirtyKilohertz += sound.SampleRate > 30_000 ? 1 : 0;
                identical += sound.Riff.AsSpan().SequenceEqual(stored) ? 1 : 0;
                if (expected.ContainsKey(key))
                {
                    pinned[key] = (sound.SampleRate, sound.BitsPerSample, sound.Channels, sound.Riff.Length,
                        Convert.ToHexStringLower(SHA256.HashData(sound.Riff)));
                }
            }
        }

        Assert.Equal((231, 230), (all.Count, clumps.Count));
        Assert.Equal(21_905 + 1_106, leaves);
        Assert.Equal((3521, 3518, 3518), (audio, playable, identical));
        Assert.Equal(58_791_424, frames);
        Assert.Equal(10, aboveThirtyKilohertz);
        Assert.Equal(80, perClump.GetValueOrDefault("global_s.clp"));
        Assert.Equal(
            ["c1/CRB_2/CRB_2_S.clp!#0C5EF9E7", "c1/CRB_2/CRB_2_S.clp!#BE44BB3C", "c1/MILL_4/MILL_4_S.clp!#1EB0CF0D"],
            notOffered.Order(StringComparer.Ordinal));
        Assert.Equal(expected, pinned);
    }

    /// <summary>
    ///     The control: the PS2 disc's 227 clumps (21,092 sections, 1,118 voice bank entries) are asked the same and
    ///     hold no RIFF WAVE, so none is marked as one; what they list as audio is the console's own ADPCM sounds
    ///     (<c>BosClumpSoundRetailTests</c>).
    /// </summary>
    [Fact]
    public void BosPs2Clumps_HoldNoRiffWave()
    {
        var data = BosMeshRetailCorpus.RequirePs2Data();
        var token = TestContext.Current.CancellationToken;
        var clumps = BosMeshRetailCorpus.ClumpFiles(data).Where(BosClumpBackend.TryProbe).ToList();

        var (leaves, otherAudio, marked) = (0, 0, 0);
        foreach (var path in clumps)
        {
            using var session = AssetBrowseSession.OpenArchive(path, sniffContent: true, cancellationToken: token);
            foreach (var node in Leaves(session.Root))
            {
                leaves++;
                otherAudio += node is { Kind: AssetNodeKind.Audio, IsClumpSound: false } ? 1 : 0;
                marked += node.IsPlayableRiffWave ? 1 : 0;
            }
        }

        Assert.Equal((227, 21_092 + 1_118), (clumps.Count, leaves));
        Assert.Equal((0, 0), (otherAudio, marked));
    }

    /// <summary>
    ///     Both 1995 demos (one DAGGER.SND, the same bytes in each) mount it as an Arena-form archive, and every one of
    ///     its 103 records plays from Explore's classic mount at its stored index with the sound id the DSND record
    ///     built over the same index carries: ids 1 to 103, 1,542,672 samples in all. SOUND19 is index 102, stored
    ///     last. Pins: index 0 (sound 1, 24,832 samples) and index 102 (sound 19, 87,777) by WAV hash, and indices 17,
    ///     18 and 101 (sounds 38, 40 and 103) by id. Near misses: the retail-only route, which refused every record as
    ///     NoArchive, and a read by id minus one, which takes another record at 97 of the 103 positions.
    /// </summary>
    /// <param name="build">The demo's build folder under Sample, after the common prefix.</param>
    /// <param name="root">The install root inside it.</param>
    [Theory]
    [InlineData("1995-10, PC - Demo)", "")]
    [InlineData("1995-11-9, PC - Demo)", "Game")]
    public void The1995Demos_PlayEveryDsndRecordFromTheirArenaFormDaggerSnd(string build, string root)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var folder = RealAssetPaths.SampleDirectory(DaggerfallPrefix + build);
        Assert.SkipWhen(folder is null, RealAssetPaths.SkipMessage(DaggerfallPrefix + build));
        var install = string.IsNullOrEmpty(root) ? folder : Path.Combine(folder, root);
        var token = TestContext.Current.CancellationToken;
        var profile = ClassicGameLocator.DetectFromDirectory(install);
        Assert.Equal(BethesdaGame.Daggerfall, profile?.Game);
        var sounds = DaggerfallSoundFile.Open(Path.Combine(install, "ARENA2", DaggerfallSoundFile.FileName));
        using var fileSystem = GameFileSystem.OpenGameRoot(profile!, install);

        var clips = Enumerable.Range(0, 104).Select(index => DaggerfallSoundSource.Read(fileSystem, index, token))
            .ToList();
        var read = clips.Take(103).ToList();

        Assert.Equal(103, sounds.Count);
        Assert.All(read, static clip => Assert.Equal(DaggerfallSoundRefusal.None, clip.Refusal));
        Assert.Equal(DaggerfallSoundRefusal.NoRecord, clips[103].Refusal);
        Assert.Equal(Enumerable.Range(0, 103).Select(index => (uint?)sounds.SoundId(index)),
            read.Select(static clip => clip.SoundId));
        Assert.Equal(Enumerable.Range(1, 103).Select(static id => (uint?)id),
            read.Select(static clip => clip.SoundId).Order());
        Assert.Equal(1_542_672, read.Sum(static clip => clip.Audio!.Value.Riff.Length - 44));
        Assert.Equal(97, read.Count(static clip => clip.SoundId != (uint)(clip.Index + 1)));
        Assert.Equal(((uint?)38, (uint?)40, (uint?)103), (read[17].SoundId, read[18].SoundId, read[101].SoundId));

        var record = DaggerfallRecordSource.BuildSoundRecord(sounds, 102);
        Assert.Equal(("SOUND19", (int?)102), (record.EditorId, DaggerfallSoundSource.IndexOf(record)));
        Assert.Equal(((uint?)1, 24_832 / 11025d, 44 + 24_832,
            "c9b0ad22b8790ad4b4c38a4d1fbccb5caee17e0879ec694022f1996203bc1a11"), Pin(read[0]));
        Assert.Equal(((uint?)19, 87_777 / 11025d, 44 + 87_777,
            "25e40413138a3815eae912a0b5b9e5cc8ed83978eb8e5f8ebb42f345293ae1d7"), Pin(read[102]));
    }

    /// <summary>A clip's sound id, length in seconds, WAV length and WAV SHA-256.</summary>
    private static (uint? SoundId, double Seconds, int Length, string Sha256) Pin(DaggerfallSoundClip clip)
    {
        var riff = clip.Audio!.Value.Riff;
        return (clip.SoundId, clip.DurationSeconds, riff.Length, Convert.ToHexStringLower(SHA256.HashData(riff)));
    }

    /// <summary>Every node under <paramref name="root" /> that is not a folder.</summary>
    private static List<AssetNode> Leaves(AssetNode root)
    {
        var pending = new Stack<AssetNode>([root]);
        var leaves = new List<AssetNode>();
        while (pending.Count > 0)
        {
            var node = pending.Pop();
            if (node.Kind != AssetNodeKind.Folder)
            {
                leaves.Add(node);
            }

            foreach (var child in node.Children)
            {
                pending.Push(child);
            }
        }

        return leaves;
    }
}
