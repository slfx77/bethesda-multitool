using System.Buffers.Binary;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Formats.Archives;
using BethesdaMultitool.Core.Formats.BrotherhoodOfSteel;
using BethesdaMultitool.Core.Utils;
using BethesdaMultitool.Tests.Core.Formats.BrotherhoodOfSteel;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.AssetBrowse;

/// <summary>
///     Opt-in checks (<c>RUN_BUCKET_B=1</c>) of every sound with no RIFF header on the PS2 and Xbox discs of Fallout:
///     Brotherhood of Steel, through the session the Assets pane opens. The expected counts, lengths and WAV hashes
///     come from Python readers and decoders written apart from the app (BOS-PS2-AUDIO oracle/expected.py and
///     xpins.py, December 15, 2026); one test decodes the same blocks with FFmpeg and one compares the two discs.
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class BosClumpSoundRetailTests
{
    /// <summary>The PS2 disc: clump and section name to rate, channels, frames, loop and the WAV's SHA-256.</summary>
    private static readonly Dictionary<string, (int Rate, int Channels, int Frames, bool? Loops, string Sha256)>
        Ps2Pins = new(StringComparer.Ordinal)
        {
            ["MOVIES.CLP!chapter1_intro.va1"] = (48000, 2, 2_883_356, false,
                "d72d73208b3469e09064e02c67771814464bc9955df70a41e97fff8675d2d7c7"),
            ["MOVIES.CLP!chapter2_intro.va1"] = (48000, 2, 2_679_068, false,
                "a7b160767321e5fa467621ec79399a40d291646965c5a3ca2130a47b8a5adb0c"),
            ["SFX.CLP!iplogo.va1"] = (48000, 2, 629_020, false,
                "a61fffcddb0427311806e24553871a1aabd8d2e443ba37b9b8cca1b48ae49eaa"),
            ["SFX.CLP!mx_pc_death.va1"] = (48000, 2, 492_828, true,
                "ac7c3477ff79278186b6dd1708aef72377937afc360ad8bcfab4901475451546"),
            ["SFX.CLP!ruby_idle_03c.va1"] = (23977, 1, 64_484, false,
                "06fbddaa122d02de86a78c122cd4640125173e517fc46d3c21c2b1986bcaadf0"),
            ["SFX.CLP!mx_amb_town1a.va1"] = (48000, 2, 5_944_092, true,
                "6a22de6a6fe5367bab6978adac9fa0a99680680870e1d5eac1fc0a14b470bade"),
            ["SFX.CLP!amb_desert_wind.va1"] = (48000, 2, 594_356, false,
                "a824eaea78ab975d7bc41931be3df76fb4289a36a0700c9d61411a9fc2d69020"),
            ["SFX.CLP!#8CB950EA"] = (22050, 1, 3_584, false,
                "adde826ab25eb81fe39bd1c316051100b10c0aa404423322a708df6ede5453f9"),
            ["SFX.CLP!#3AC3A6E5"] = (23977, 1, 6_384, false,
                "8662979f49a4ef91614a6f66083d6ace945c5afd70bcf72e96add95010e860b8"),
            ["SFX.CLP!#E52B9654"] = (23977, 1, 30_632, true,
                "6a0d6d74713e35fc41ec9794c1033f7c793512373ae187593342ff7199201231"),
            ["VA1.CLP!#50A355B1"] = (23977, 1, 90_188, false,
                "51a86fe3ff33cf9eea04b99f3acb16713c11e86e4d420740a4caf48edbf98524")
        };

    /// <summary>
    ///     Each of the 21,092 sections is asked for its head, 6,859 are sounds and every one of them plays: 3,521
    ///     <c>VAGp</c> files and 3,338 streams, 124 of them stereo, by the frame. No voice bank is offered, and no RIFF
    ///     WAVE is found, which is the other console's form.
    /// </summary>
    [Fact]
    public void EverySoundOfThePs2DiscPlays()
    {
        var data = BosMeshRetailCorpus.RequirePs2Data();
        var token = TestContext.Current.CancellationToken;
        var clumps = BosMeshRetailCorpus.ClumpFiles(data).Where(BosClumpBackend.TryProbe).ToList();
        var sections = 0;
        var perClump = new SortedDictionary<string, int>(StringComparer.Ordinal);
        var forms = new Dictionary<(bool Stream, int Channels, bool? Loops), int>();
        var frames = new Dictionary<(bool Stream, int Channels), long>();
        var pinned = new Dictionary<string, (int Rate, int Channels, int Frames, bool? Loops, string Sha256)>(
            StringComparer.Ordinal);
        foreach (var path in clumps)
        {
            var clump = Path.GetFileName(path).ToUpperInvariant();
            using var session = AssetBrowseSession.OpenArchive(path, sniffContent: true, cancellationToken: token);
            foreach (var node in Leaves(session.Root))
            {
                if (node.VirtualPath.StartsWith(BosClumpBackend.VoiceFolder, StringComparison.OrdinalIgnoreCase))
                {
                    // The voice banks' lines, which BosVoiceLineRetailTests counts.
                    continue;
                }

                sections++;
                Assert.False(node.IsPlayableRiffWave);
                Assert.Equal(node.IsClumpSound, node.Kind == AssetNodeKind.Audio);
                if (!node.IsClumpSound)
                {
                    continue;
                }

                var bytes = session.FileSystem.TryReadAllBytes(node.VirtualPath);
                Assert.NotNull(bytes);
                var sound = Assert.IsType<BosPs2Sound>(BosClumpSound.TryRead(bytes, node.Name));
                var played = Assert.NotNull(AssetAudioSource.TryLoad(session, node, token));
                Assert.Equal((sound.SampleRate, sound.Channels, sound.FrameCount),
                    (played.SampleRate, played.Channels, played.FrameCount));
                var group = clump.EndsWith("_S.CLP", StringComparison.Ordinal) ? "_S banks" : clump;
                perClump[group] = perClump.GetValueOrDefault(group) + 1;
                var form = (sound.IsStream, sound.Channels, sound.Loops);
                forms[form] = forms.GetValueOrDefault(form) + 1;
                var length = (sound.IsStream, sound.Channels);
                frames[length] = frames.GetValueOrDefault(length) + sound.FrameCount;
                if (Ps2Pins.ContainsKey(clump + "!" + node.Name))
                {
                    pinned[clump + "!" + node.Name] = (sound.SampleRate, sound.Channels, sound.FrameCount, sound.Loops,
                        Convert.ToHexStringLower(SHA256.HashData(played.Riff)));
                }
            }
        }

        Assert.Equal((227, 21_092), (clumps.Count, sections));
        Assert.Equal(new Dictionary<string, int>(StringComparer.Ordinal)
        {
            ["_S banks"] = 3430,
            ["CAINS.CLP"] = 7,
            ["CYRUSS.CLP"] = 7,
            ["INVENTRY.CLP"] = 19,
            ["MOVIES.CLP"] = 6,
            ["NADIAS.CLP"] = 7,
            ["PATTYS.CLP"] = 5,
            ["RHOMBUSS.CLP"] = 6,
            ["SFX.CLP"] = 2958,
            ["SOUND.CLP"] = 1,
            ["VA1.CLP"] = 407,
            ["VAULTDS.CLP"] = 6
        }, perClump.ToDictionary(static pair => pair.Key, static pair => pair.Value, StringComparer.Ordinal));
        Assert.Equal(new Dictionary<(bool Stream, int Channels, bool? Loops), int>
        {
            [(false, 1, false)] = 3514,
            [(false, 1, true)] = 7,
            [(true, 1, false)] = 3213,
            [(true, 1, true)] = 1,
            [(true, 2, false)] = 49,
            [(true, 2, true)] = 75
        }, forms);
        Assert.Equal(new Dictionary<(bool Stream, int Channels), long>
        {
            [(false, 1)] = 53_737_068,
            [(true, 1)] = 314_839_448,
            [(true, 2)] = 486_248_168
        }, frames);
        Assert.Equal(Ps2Pins, pinned);
    }

    /// <summary>
    ///     The Xbox disc: of its 21,905 sections, 3,328 in SFX.CLP and VA1.CLP are streams and every one plays, 3,217
    ///     mono at 24,000 Hz and 111 stereo at 48,000 Hz, by the frame. Its RIFF WAVE sounds keep their own route, and
    ///     no section is taken for a PS2 sound. Near misses: five <c>.vat</c> voice banks, whose head is a mono
    ///     stream's, and 107 sections that fit both layouts. Three streams fit both for their first 4,096 bytes, and
    ///     two of them are pinned: <c>fallout_trailer_final.va1</c> and <c>#83F3A7DA</c>.
    /// </summary>
    [Fact]
    public void EveryStreamOfTheXboxDiscPlays()
    {
        var resx = BosMeshRetailCorpus.RequireXboxResx();
        var token = TestContext.Current.CancellationToken;
        var expected = new Dictionary<string, (int Rate, int Channels, int Frames, string Sha256)>(
            StringComparer.Ordinal)
        {
            ["SFX.CLP!ruby_idle_03c.va1"] = (24000, 1, 69_120,
                "6d02bb5187b66c72c782176859fadbc0a71a94882798d47716cf913b00f218d4"),
            ["SFX.CLP!amb_desert_wind.va1"] = (48000, 2, 1_054_016,
                "b2bb67f2e36cfbae722ad79b2f53cd25d0fada744ed014c96b981f3e4e352cdb"),
            ["SFX.CLP!mx_pc_death.va1"] = (48000, 2, 493_312,
                "599ff11000e57fc8852cf104f7d6d381f6f094bd814b81b66b5cb638be4e15f1"),
            ["SFX.CLP!amb_lab1_pl2.va1"] = (48000, 2, 3_753_728,
                "12a41316cad898d13fe4dd105ac9fc412650d63eb34cacc22ac7efb4fb874740"),
            ["SFX.CLP!fallout_trailer_final.va1"] = (48000, 2, 2_852_608,
                "db0ee9d8bff1794a2c90ef1d3c10ce8268012df112873721f1f77a4c9e6c0068"),
            ["SFX.CLP!#83F3A7DA"] = (24000, 1, 101_888,
                "3fae535028dacdc40cffa69370c4b5883a97f433d6e864bee7b253ad0a6f2dcf"),
            ["SFX.CLP!#004DA40A"] = (24000, 1, 36_352,
                "18c6c69d49be1ba520fdab95d4860348775ddaf9ea7275316d0e4d346f695eea"),
            ["SFX.CLP!#6580B62A"] = (48000, 2, 1_017_600,
                "f70433538f0d97b0ff0662e9b9f9f9ad8192da251860dcf404b874575de3a91e"),
            ["VA1.CLP!#53D9CFBC"] = (24000, 1, 36_352,
                "55391f6a5698a31b9638eb01f9b9e259fa1ff9ef5448b784e722ed95dc98c440"),
            ["VA1.CLP!#0C6CC0D4"] = (48000, 2, 1_054_016,
                "b2bb67f2e36cfbae722ad79b2f53cd25d0fada744ed014c96b981f3e4e352cdb")
        };
        var sections = 0;
        var streamNames = 0;
        var streams = new SortedDictionary<string, int>(StringComparer.Ordinal);
        var frames = new SortedDictionary<int, long>();
        var pinned = new Dictionary<string, (int Rate, int Channels, int Frames, string Sha256)>(
            StringComparer.Ordinal);
        foreach (var path in BosMeshRetailCorpus.ClumpFiles(resx).Where(BosClumpBackend.TryProbe))
        {
            var clump = Path.GetFileName(path).ToUpperInvariant();
            using var session = AssetBrowseSession.OpenArchive(path, sniffContent: true, cancellationToken: token);
            foreach (var node in Leaves(session.Root))
            {
                if (node.VirtualPath.StartsWith(BosClumpBackend.VoiceFolder, StringComparison.OrdinalIgnoreCase))
                {
                    // The voice banks' lines, which BosVoiceLineRetailTests counts.
                    continue;
                }

                sections++;
                var named = node.Name.Contains(".va1", StringComparison.Ordinal);
                streamNames += named ? 1 : 0;
                Assert.True(!named || node.IsClumpSound, node.Name);
                if (!node.IsClumpSound)
                {
                    continue;
                }

                Assert.Equal((AssetNodeKind.Audio, false), (node.Kind, node.IsPlayableRiffWave));
                var bytes = session.FileSystem.TryReadAllBytes(node.VirtualPath);
                Assert.NotNull(bytes);
                var stream = Assert.IsType<BosXboxStream>(BosClumpSound.TryRead(bytes, node.Name));
                var played = Assert.NotNull(AssetAudioSource.TryLoad(session, node, token));
                Assert.Equal((stream.SampleRate, stream.Channels, stream.FrameCount),
                    (played.SampleRate, played.Channels, played.FrameCount));
                var key = $"{clump} {stream.Channels} ch {stream.SampleRate}";
                streams[key] = streams.GetValueOrDefault(key) + 1;
                frames[stream.Channels] = frames.GetValueOrDefault(stream.Channels) + stream.FrameCount;
                if (expected.ContainsKey(clump + "!" + node.Name))
                {
                    pinned[clump + "!" + node.Name] = (stream.SampleRate, stream.Channels, stream.FrameCount,
                        Convert.ToHexStringLower(SHA256.HashData(played.Riff)));
                }
            }
        }

        Assert.Equal((21_905, 475), (sections, streamNames));
        Assert.Equal(new Dictionary<string, int>(StringComparer.Ordinal)
        {
            ["SFX.CLP 1 ch 24000"] = 2816,
            ["SFX.CLP 2 ch 48000"] = 102,
            ["VA1.CLP 1 ch 24000"] = 401,
            ["VA1.CLP 2 ch 48000"] = 9
        }, streams.ToDictionary(static pair => pair.Key, static pair => pair.Value, StringComparer.Ordinal));
        Assert.Equal(new Dictionary<int, long> { [1] = 381_021_696, [2] = 449_892_352 },
            frames.ToDictionary(static pair => pair.Key, static pair => pair.Value));
        Assert.Equal(expected, pinned);
    }

    /// <summary>
    ///     The two discs hold the same recording, so each checks how the other is read. Over three seconds from the
    ///     middle of <c>amb_lab1_pl2.va1</c>, the PS2 stream 28 samples later (its zero block), left goes with left and
    ///     right with right at 0.999 and more; crossed, the two sides agree at about 0.53. A wrong side order, rate or
    ///     block layout on either disc breaks it.
    /// </summary>
    [Fact]
    public void TheTwoDiscsAgreeOnRateAndSides()
    {
        const string name = "amb_lab1_pl2.va1";
        const int first = 1_500_000;
        const int count = 144_000;
        var data = BosMeshRetailCorpus.RequirePs2Data();
        var resx = BosMeshRetailCorpus.RequireXboxResx();
        var token = TestContext.Current.CancellationToken;

        var ps2 = Read(Path.Combine(data, "SFX.CLP"), name);
        var xbox = Read(BosMeshRetailCorpus.ClumpFiles(resx).Single(static path =>
            Path.GetFileName(path).Equals("sfx.clp", StringComparison.OrdinalIgnoreCase)), name);
        var one = ps2.Decode(token);
        var other = xbox.Decode(token);

        Assert.Equal((48000, 2, 48000, 2), (ps2.SampleRate, ps2.Channels, xbox.SampleRate, xbox.Channels));
        Assert.InRange(Agreement(0, 0), 0.999, 1.0);
        Assert.InRange(Agreement(1, 1), 0.999, 1.0);
        Assert.InRange(Agreement(0, 1), 0.3, 0.8);
        Assert.InRange(Agreement(1, 0), 0.3, 0.8);

        double Agreement(int ps2Side, int xboxSide)
        {
            double sumA = 0, sumB = 0, sumAa = 0, sumBb = 0, sumAb = 0;
            for (var frame = 0; frame < count; frame++)
            {
                double a = one[(first + 28 + frame) * 2 + ps2Side];
                double b = other[(first + frame) * 2 + xboxSide];
                sumA += a;
                sumB += b;
                sumAa += a * a;
                sumBb += b * b;
                sumAb += a * b;
            }

            return (count * sumAb - sumA * sumB) /
                   Math.Sqrt((count * sumAa - sumA * sumA) * (count * sumBb - sumB * sumB));
        }
    }

    /// <summary>
    ///     FFmpeg's own PS2 ADPCM decoder gives the same samples: each side of five streams, gathered here from the
    ///     stored bytes and handed to it as a <c>VAGp</c> file, differs from the app's channel by 100 of 32,768 at most
    ///     (63 was the most measured over twelve streams), which is the two decoders' rounding. Near miss: the other
    ///     side of a stereo stream, which differs by thousands.
    /// </summary>
    [Fact]
    public async Task FfmpegDecodesTheSameSamples()
    {
        var data = BosMeshRetailCorpus.RequirePs2Data();
        Assert.SkipUnless(FfmpegLocator.IsAvailable, "FFmpeg is the second decoder.");
        var token = TestContext.Current.CancellationToken;
        var folder = Directory.CreateTempSubdirectory("bmt-bos-ps2-ffmpeg-").FullName;
        try
        {
            foreach (var key in new[]
                     {
                         "MOVIES.CLP!chapter1_intro.va1", "SFX.CLP!iplogo.va1", "SFX.CLP!mx_pc_death.va1",
                         "SFX.CLP!ruby_idle_03c.va1", "VA1.CLP!#50A355B1"
                     })
            {
                var parts = key.Split('!');
                using var backend = BosClumpBackend.Open(Path.Combine(data, parts[0]));
                var section = backend.Extract(backend.ListFiles().First(entry => entry.FullPath == parts[1]));
                Assert.True(BosPs2Sound.TryRead(section, parts[1], out var sound, out var error), error);
                var samples = sound.Decode(token);
                var other = new int[sound.Channels];
                for (var channel = 0; channel < sound.Channels; channel++)
                {
                    var stored = sound.Channels == 1 ? section : StoredSide(section, 1 - channel);
                    var expected = await DecodeWithFfmpegAsync(stored, sound.SampleRate, folder, token);
                    Assert.True(expected.Length >= sound.FrameCount);
                    var most = 0;
                    for (var frame = 0; frame < sound.FrameCount; frame++)
                    {
                        most = Math.Max(most, Math.Abs(expected[frame] - samples[frame * sound.Channels + channel]));
                        other[channel] = Math.Max(other[channel],
                            Math.Abs(expected[frame] - samples[frame * sound.Channels + sound.Channels - 1 - channel]));
                    }

                    Assert.True(most <= 100, $"{key} channel {channel}: {most}");
                }

                Assert.All(sound.Channels == 2 ? other : [], static difference => Assert.True(difference > 1000));
            }
        }
        finally
        {
            Directory.Delete(folder, true);
        }
    }

    private static BosClumpSound Read(string clump, string name)
    {
        using var backend = BosClumpBackend.Open(clump);
        var sound = BosClumpSound.TryRead(
            backend.Extract(backend.ListFiles().First(entry => entry.FullPath == name)), name);
        return Assert.IsAssignableFrom<BosClumpSound>(sound);
    }

    /// <summary>Every second 1,024 bytes of a stereo stream, from the first or the second.</summary>
    private static byte[] StoredSide(byte[] section, int unit)
    {
        var side = new byte[section.Length / 2];
        for (var at = 0; at < side.Length; at += 1024)
        {
            section.AsSpan(at * 2 + unit * 1024, 1024).CopyTo(side.AsSpan(at));
        }

        return side;
    }

    /// <summary>The blocks as FFmpeg decodes them, under a <c>VAGp</c> header of the mono version, 0x20.</summary>
    private static async Task<short[]> DecodeWithFfmpegAsync(byte[] blocks, int rate, string folder,
        CancellationToken token)
    {
        var header = new byte[48];
        "VAGp"u8.CopyTo(header);
        header[7] = 0x20;
        BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(12), blocks.Length);
        BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(16), rate);
        var input = Path.Combine(folder, "side.vag");
        var output = Path.Combine(folder, "side.raw");
        await File.WriteAllBytesAsync(input, [.. header, .. blocks], token);
        var start = new ProcessStartInfo(FfmpegLocator.FfmpegPath!)
        {
            UseShellExecute = false,
            CreateNoWindow = true
        };
        foreach (var argument in new[] { "-v", "error", "-y", "-i", input, "-f", "s16le", output })
        {
            start.ArgumentList.Add(argument);
        }

        using var process = Process.Start(start)!;
        await process.WaitForExitAsync(token);
        Assert.Equal(0, process.ExitCode);
        return MemoryMarshal.Cast<byte, short>(await File.ReadAllBytesAsync(output, token)).ToArray();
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
