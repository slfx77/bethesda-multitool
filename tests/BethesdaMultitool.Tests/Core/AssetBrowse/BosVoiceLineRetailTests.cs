using System.Security.Cryptography;
using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Formats.Archives;
using BethesdaMultitool.Core.Formats.BrotherhoodOfSteel;
using BethesdaMultitool.Core.Formats.Bsa.Index;
using BethesdaMultitool.Tests.Core.Formats.BrotherhoodOfSteel;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.AssetBrowse;

/// <summary>
///     Opt-in checks (<c>RUN_BUCKET_B=1</c>) of the spoken lines in the voice banks of Fallout: Brotherhood of Steel's
///     PS2 and Xbox discs, through the session the Assets pane opens. The counts, lengths and WAV hashes come from
///     Python readers and decoders written apart from the app (BOS-VOICE-LINES oracle/pins.py, heads.py and rates.py,
///     December 15, 2026).
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class BosVoiceLineRetailTests
{
    /// <summary>
    ///     The PS2 disc: 26 banks hold 633 recordings and 485 face animations. 19 recordings are empty and three, one
    ///     recording stored three times, are not in the console's codec; the other 611 play, 141,629,712 samples.
    /// </summary>
    [Fact]
    public void EveryPs2LinePlaysButOneRecording()
    {
        var census = Census(BosMeshRetailCorpus.RequirePs2Data(), new(StringComparer.Ordinal)
        {
            ["BAR_T.CLP!Ruby_02.vag"] = (23977, 87_836,
                "0370103774a5ab5adef379b0cd28b256b6aaea135e0eceb698790d6c28dd1ea5"),
            ["BAR_T.CLP!armpit_1.vag"] = (23977, 320_600,
                "610c363f4ccda17b4fadeef97f1d20edfc75ab956e60fe6e30016658606395a0"),
            ["GARDEN_T.CLP!gpsycho_idle_04b.vag"] = (23977, 101_976,
                "fc7bceafd4b45974c9d38bf24efd52bbdfba7995ce6db0079cc8f71d0c62b581"),
            ["LAB_2A_T.CLP!Code_01.vag"] = (23977, 37_856,
                "21fe5e913d18cc3764bf056469a9f60d7133c10915d03de4acc94c9132ee5e23")
        });

        Assert.Equal((26, 485, 19), (census.Banks, census.Animations, census.Empty));
        Assert.Equal(["ruby_24a.vag", "ruby_24a.vag", "ruby_24a~1.vag"], census.Refused.Order(StringComparer.Ordinal));
        Assert.Equal(new Dictionary<int, (int, long)> { [23977] = (611, 141_629_712) }, census.ByRate);
    }

    /// <summary>
    ///     The Xbox disc: 26 banks hold 627 recordings and 479 face animations. 25 recordings are empty; 583 play at
    ///     24,000 Hz, 149,873,152 samples, and the 19 RIFF WAVE ones at their header's 22,050 Hz. Near misses: 17
    ///     entries whose first 4,096 bytes would also pass as a PS2 line or as stereo, <c>Code_01</c> among them.
    /// </summary>
    [Fact]
    public void EveryXboxLinePlays()
    {
        var census = Census(BosMeshRetailCorpus.RequireXboxResx(), new(StringComparer.Ordinal)
        {
            ["BAR_T.CLP!Ruby_02.vag"] = (24000, 101_888,
                "866971dc643e7514be43777886134e595a60cf67154c1c6c509d62f70b9245de"),
            ["BAR_T.CLP!armpit_1.vag"] = (24000, 331_264,
                "b1aa383398e7c2fd8124d97f0fd0e5c9c1fac3359f8d7e8e8b66bb7496af01c9"),
            ["LAB_2A_T.CLP!Code_01.vag"] = (24000, 69_120,
                "be2891e346139f3bfa364e4c5c0ab39f9bb0bc092010d9a09c7b7ad64b51c2d3"),
            ["GARDEN_T.CLP!gpsycho_idle_04b.vag"] = (22050, 98_304,
                "8180e1e4c41bf74f766f5f1327d85b4fc193bbc8f0d8ab52dded1cd45483e8a2"),
            ["GARDEN_T.CLP!gpsycho_death_05xd.vag"] = (22050, 32_768,
                "d65b1d65e03259e4658b22fe4ab9d8bcc330d30ca3569760a2969d18fd726ddc")
        });

        Assert.Equal((26, 479, 25), (census.Banks, census.Animations, census.Empty));
        Assert.Empty(census.Refused);
        Assert.Equal(new Dictionary<int, (int, long)>
        {
            [24000] = (583, 149_873_152),
            [22050] = (19, 17 * 98_304 + 2 * 32_768)
        }, census.ByRate);
    }

    /// <summary>
    ///     The two discs check each other's rate: over the 311 lines both hold under one name, the last audible sample
    ///     falls within 10 ms (median) at 23,976.5625 and 24,000 Hz. Near miss: at the 22,050 Hz the Xbox program first
    ///     states, the median difference is 0.9 s.
    /// </summary>
    [Fact]
    public void TheTwoDiscsAgreeOnTheRate()
    {
        var ps2 = Lengths(BosMeshRetailCorpus.RequirePs2Data());
        var xbox = Lengths(BosMeshRetailCorpus.RequireXboxResx());
        var shared = ps2.Keys.Intersect(xbox.Keys, StringComparer.Ordinal)
            .GroupBy(static key => key[(key.IndexOf('!', StringComparison.Ordinal) + 1)..], StringComparer.Ordinal)
            .Select(static group => group.Order(StringComparer.Ordinal).First())
            .Where(key => ps2[key] > 0)
            .ToList();

        Assert.Equal(311, shared.Count);
        Assert.InRange(Median(BosXboxStream.MonoSampleRate), 0, 0.01);
        Assert.InRange(Median(22_050), 0.85, 0.95);

        double Median(double rate)
        {
            var apart = shared.Select(key => Math.Abs(xbox[key] / rate - ps2[key] / BosVoiceBank.SampleRate)).Order()
                .ToList();
            return apart[apart.Count / 2];
        }
    }

    /// <summary>What the Assets tree lists under <c>voices</c>, and what of it plays.</summary>
    private sealed record Lines(int Banks, int Animations, int Empty, List<string> Refused,
        Dictionary<int, (int Count, long Frames)> ByRate);

    private static Lines Census(string root, Dictionary<string, (int Rate, int Frames, string Sha256)> expected)
    {
        var token = TestContext.Current.CancellationToken;
        var (banks, animations, empty) = (0, 0, 0);
        var refused = new List<string>();
        var byRate = new Dictionary<int, (int Count, long Frames)>();
        var pinned = new Dictionary<string, (int Rate, int Frames, string Sha256)>(StringComparer.Ordinal);
        foreach (var path in BosMeshRetailCorpus.ClumpFiles(root).Where(BosClumpBackend.TryProbe))
        {
            var clump = Path.GetFileName(path).ToUpperInvariant();
            using var session = AssetBrowseSession.OpenArchive(path, sniffContent: true, cancellationToken: token);
            if (session.Root.Children.SingleOrDefault(static child => child.Name == BosClumpBackend.VoiceFolder) is not
                { } folder)
            {
                continue;
            }

            banks++;
            foreach (var node in folder.Children)
            {
                if (Path.GetExtension(node.Name).Equals(".anm", StringComparison.OrdinalIgnoreCase))
                {
                    Assert.Equal((AssetNodeKind.Raw, false), (node.Kind, AssetAudioSource.CanPlay(node)));
                    animations++;
                    continue;
                }

                if (node.Size == 0)
                {
                    Assert.False(AssetAudioSource.CanPlay(node));
                    empty++;
                    continue;
                }

                if (!AssetAudioSource.CanPlay(node))
                {
                    refused.Add(node.Name.ToLowerInvariant());
                    continue;
                }

                Assert.True(node.IsClumpSound);
                var played = Assert.NotNull(AssetAudioSource.TryLoad(session, node, token));
                Assert.Equal(1, played.Channels);
                var (count, frames) = byRate.GetValueOrDefault(played.SampleRate);
                byRate[played.SampleRate] = (count + 1, frames + played.FrameCount);
                if (expected.ContainsKey(clump + "!" + node.Name))
                {
                    pinned[clump + "!" + node.Name] = (played.SampleRate, played.FrameCount,
                        Convert.ToHexStringLower(SHA256.HashData(played.Riff)));
                }
            }
        }

        Assert.Equal(expected, pinned);
        return new Lines(banks, animations, empty, refused, byRate);
    }

    /// <summary>
    ///     Samples up to the last audible one (over 60 of 32,768) of every line with no header, by clump and name; the
    ///     last of a repeated name stands, which holds the same bytes.
    /// </summary>
    private static Dictionary<string, int> Lengths(string root)
    {
        var token = TestContext.Current.CancellationToken;
        var lengths = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var path in BosMeshRetailCorpus.ClumpFiles(root).Where(BosClumpBackend.TryProbe))
        {
            using var reader = ArchiveReader.Open(path);
            foreach (var entry in reader.ListFiles())
            {
                if (entry.FolderPath == BosClumpBackend.VoiceFolder &&
                    !entry.Name.Contains(BosClumpBackend.DuplicateSeparator, StringComparison.Ordinal) &&
                    BosVoiceLineSound.TryRead(reader.Extract(entry), entry.Name, out var sound, out _) &&
                    sound.ExactSampleRate > 22_050)
                {
                    lengths[$"{Path.GetFileName(path).ToUpperInvariant()}!{entry.Name.ToLowerInvariant()}"] =
                        Array.FindLastIndex(sound.Decode(token), static sample => Math.Abs((int)sample) > 60) + 1;
                }
            }
        }

        return lengths;
    }
}
