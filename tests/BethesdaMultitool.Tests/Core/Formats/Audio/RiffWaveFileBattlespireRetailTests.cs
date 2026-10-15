using BethesdaMultitool.Core.Formats.Audio;
using BethesdaMultitool.Core.Formats.Bsa.Index;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Audio;

/// <summary>
///     Opt-in (<c>RUN_BUCKET_B=1</c>): what <c>audio info</c> reports for Battlespire's SPIRE.SND, read through
///     <see cref="RiffWaveFile" />. The figures were measured 2026-10-14 by an independent Python walk of the archive
///     (NOTES.txt of the classic-media-leftovers-20261014 package); the 1997 CD's spire.snd is the same file (md5
///     02fa0f81...). The duration is the data chunk's: 345 of the 370 entries carry a LIST chunk after it and 114 an
///     18-byte fmt chunk before it, so the file less a 44-byte header, the reading until then, counts 519.408 s where
///     the data chunks hold 517.510 s.
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class RiffWaveFileBattlespireRetailTests
{
    private const string SteamBuild = @"Builds\An Elder Scrolls Legend - Battlespire (2026-8-31, Steam - Final)";

    [Fact]
    public void SpireSnd_EveryEntryReadsItsDataChunk()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var root = RealAssetPaths.SampleDirectory(SteamBuild);
        Assert.SkipWhen(root is null, RealAssetPaths.SkipMessage("Battlespire 2026-8-31 Steam build"));
        var path = Path.Combine(root, "GAMEDATA", "SPIRE.SND");
        Assert.SkipWhen(!File.Exists(path), RealAssetPaths.SkipMessage("GAMEDATA\\SPIRE.SND"));

        var waves = new List<RiffWaveFile>();
        using (var archive = ArchiveReader.Open(path))
        {
            foreach (var entry in archive.ListFiles())
            {
                var bytes = archive.Extract(entry);
                Assert.True(RiffWaveFile.IsRiffWave(bytes), $"{entry.Name} is not RIFF/WAVE");
                waves.Add(RiffWaveFile.Parse(bytes, entry.Name));
            }
        }

        Assert.Equal(370, waves.Count);
        Assert.All(waves, static wave => Assert.Equal((8, 1, 1), (wave.BitsPerSample, wave.Channels, wave.BlockAlign)));
        var byRate = waves.GroupBy(static wave => wave.SampleRate)
            .OrderBy(static group => group.Key)
            .Select(static group => (group.Key, group.Count(), group.Sum(static wave => (long)wave.FrameCount)))
            .ToList();
        Assert.Equal([(8_114, 1, 2_259L), (11_025, 280, 4_585_039L), (32_000, 89, 3_243_376L)], byRate);
        Assert.Equal(517.510460978, waves.Sum(static wave => wave.DurationSeconds), 6);

        // The near miss: the file less a 44-byte header, as DurationSeconds read it until 2026-10-14.
        Assert.Equal(519.407924902, waves.Sum(static wave => (wave.Riff.Length - 44) / (double)wave.SampleRate), 6);

        var tags = waves.GroupBy(static wave => string.Join(",", wave.ChunkTags))
            .ToDictionary(static group => group.Key, static group => group.Count());
        Assert.Equal(3, tags.Count);
        Assert.Equal(25, tags["fmt ,data"]);
        Assert.Equal(277, tags["fmt ,data,LIST"]);
        Assert.Equal(68, tags["fmt ,data,LIST,fact"]);

        // Nine declare one byte more than they hold: the pad of an odd data chunk the archive never stored.
        Assert.Equal(9, waves.Count(static wave => wave.DeclaredLength == wave.Riff.Length - RiffWaveFile.HeaderLength + 1));
        Assert.Equal(361, waves.Count(static wave => wave.DeclaredLength == wave.Riff.Length - RiffWaveFile.HeaderLength));
    }
}
