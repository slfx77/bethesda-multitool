using System.Buffers.Binary;
using System.Security.Cryptography;
using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Media.Audio.Dialogue;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.AssetBrowse;

/// <summary>
///     Opt-in (<c>RUN_BUCKET_B=1</c>): the Morrowind Xbox discs' voice lines (2002-5-18 and the Game of the Year disc,
///     2003-10-21) through the Dialogue tab's route (MW-XBOX-VOICE): Explore's plan for the build's Data Files, the
///     source it opens, the master's voiced INFOs as the loader reads them, and MorrowindVoiceLine's Locate and Read.
///     What only the real builds hold: the planner mounts Data Files itself (so the voices lie above the mount), the
///     count of voiced INFOs and of the files each disc has for them, and a decoded line's bytes. Every expected value
///     was measured on November 20, 2026 by the package's own standard-library Python, independently of this code
///     (TestOutput/matrix-plan-20261116/MW-XBOX-VOICE: tools/near_miss.py and measure/near-miss.txt for the counts,
///     tools/measure_voice.py and measure/xbox-2002.txt for the INFO and its file, tools/oracle_decode.py and
///     measure/oracle.txt for the decode: the reference note's block layout with the standard IMA tables, the 44-byte
///     PCM header written by the script itself). Near misses on the same discs, each finding 0 lines on the 2002
///     disc: the PC rule (Data Files\Sound), the .mp3 kept, the Vo folder kept.
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class MorrowindVoiceLineRetailTests
{
    /// <summary>
    ///     Every voiced INFO of the disc's master (4,513 on the 2002 disc, 6,075 on the GOTY disc, all stored as
    ///     <c>Vo\...\*.mp3</c>) is looked up through Explore's mount of Data Files: 4,494 and 6,053 are found above
    ///     Data Files as .wav, none in Data Files, and the rest (19 and 22) on neither disc. Then one line plays as the
    ///     panel plays it: INFO 646015902180220935 ("Get out of here!", Intruder, Argonian), stored
    ///     <c>Vo\a\f\Hlo_AF000e.mp3</c>, found at <c>a\f\Hlo_AF000e.wav</c> (28,092 bytes: Xbox ADPCM, mono,
    ///     32,000 Hz, 779 whole blocks) and decoded to 49,856 frames, 1.558 s, a 99,756-byte PCM RIFF; the file and
    ///     its decode are the same on both discs.
    /// </summary>
    [Theory]
    [InlineData("2002", 4_513, 4_494)]
    [InlineData("GOTY", 6_075, 6_053)]
    public async Task EveryVoicedInfo_FindsItsDiscFile_AndALinePlays(string build, int voiced, int found)
    {
        var root = Build(build);
        var cancellationToken = TestContext.Current.CancellationToken;
        var dataFiles = Path.Combine(root, "Data Files");
        var plan = ExploreSourcePlanner.Create(dataFiles, cancellationToken);
        Assert.Equal(ExploreAssetSourceKind.DataDirectory, plan.AssetKind);
        Assert.Equal(Path.TrimEndingDirectorySeparator(Path.GetFullPath(root)),
            MorrowindVoiceLine.DiscRootOf(plan.AssetPath), ignoreCase: true);

        var loaded = await RealAssetEsmCache.LoadAsync(Path.Combine(dataFiles, "Morrowind.esm"), cancellationToken);
        var lines = loaded.Records.Dialogues
            .Select(info => (Info: info, Stored: MorrowindVoiceLine.StoredPath(info)))
            .Where(line => line.Stored is not null)
            .ToList();
        await using var source = BethesdaBrowseSource.Open(plan, cancellationToken: cancellationToken);
        var session = source.Session;
        var discRoot = 0;
        var inDataFiles = 0;
        foreach (var (_, stored) in lines)
        {
            cancellationToken.ThrowIfCancellationRequested();
            switch (MorrowindVoiceLine.Locate(session.FileSystem, session.SourcePath, stored!)?.Layout)
            {
                case MorrowindVoiceLayout.XboxDiscRoot:
                    discRoot++;
                    break;
                case MorrowindVoiceLayout.DataFilesSound:
                    inDataFiles++;
                    break;
            }
        }

        Assert.Equal(voiced, lines.Count);
        Assert.All(lines, line => Assert.True(MorrowindVoiceLine.OffersPlay(line.Info)));
        Assert.Equal((found, 0), (discRoot, inDataFiles));

        var pinned = Assert.Single(lines, line => line.Info.Tes3?.Id == "646015902180220935");
        Assert.Equal(@"Vo\a\f\Hlo_AF000e.mp3", pinned.Stored);
        Assert.Equal("Get out of here!", pinned.Info.Tes3?.Response);
        var location = MorrowindVoiceLine.Locate(session.FileSystem, session.SourcePath, pinned.Stored!);
        Assert.NotNull(location);
        Assert.Equal(@"a\f\Hlo_AF000e.wav", location.Path);
        var audio = MorrowindVoiceLine.Read(session.FileSystem, session.SourcePath, location, cancellationToken);
        Assert.NotNull(audio);
        Assert.True(audio.ConvertedPcm);
        Assert.Equal((32_000, 1), (audio.SampleRate, audio.Channels));
        Assert.Equal(1.558, audio.DurationSeconds, 6);
        Assert.Equal(99_756, audio.Audio.Length);
        Assert.Equal(99_712, BinaryPrimitives.ReadInt32LittleEndian(audio.Audio.AsSpan(40)));
        Assert.Equal("022053ff324d8224851ba070035915bf7b9f67f9907996b16c6826781814c0e4",
            Convert.ToHexStringLower(SHA256.HashData(audio.Audio)));
    }

    /// <summary>
    ///     The GOTY disc's MP3 beside a wave: the two INFOs stored <c>Vo\a\m\bIdl_AM001.mp3</c> and
    ///     <c>vo\a\m\bIdl_AM001.mp3</c> (Hello 10046918283671814 and Idle 9161135422343119411, "All I ask is for a pair
    ///     of boots.") find <c>a\m\bIdl_AM001.wav</c> (49,620 bytes; 16,000 Hz mono, 88,128 frames, 5.508 s), never
    ///     the 44,722-byte MP3 of the same stem beside it.
    /// </summary>
    [Fact]
    public async Task TheGotyDiscsMp3BesideAWave_TheWavePlays()
    {
        var root = Build("GOTY");
        var cancellationToken = TestContext.Current.CancellationToken;
        var plan = ExploreSourcePlanner.Create(Path.Combine(root, "Data Files"), cancellationToken);
        await using var source = BethesdaBrowseSource.Open(plan, cancellationToken: cancellationToken);
        var session = source.Session;

        var upper = MorrowindVoiceLine.Locate(session.FileSystem, session.SourcePath, @"Vo\a\m\bIdl_AM001.mp3");
        var lower = MorrowindVoiceLine.Locate(session.FileSystem, session.SourcePath, @"vo\a\m\bIdl_AM001.mp3");

        Assert.True(File.Exists(Path.Combine(root, "a", "m", "bIdl_AM001.mp3")));
        Assert.NotNull(upper);
        Assert.Equal(@"a\m\bIdl_AM001.wav", upper.Path);
        Assert.Equal(upper, lower);
        var audio = MorrowindVoiceLine.Read(session.FileSystem, session.SourcePath, upper, cancellationToken);
        Assert.NotNull(audio);
        Assert.Equal((16_000, 1), (audio.SampleRate, audio.Channels));
        Assert.Equal(5.508, audio.DurationSeconds, 6);
        Assert.Equal(176_300, audio.Audio.Length);
        Assert.Equal("0b330e4ca4544c9ad6e4277fb2cb360a5f06fe9bd2385e2cc9f66fb8d55b8465",
            Convert.ToHexStringLower(SHA256.HashData(audio.Audio)));
    }

    private static string Build(string build)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var root = build == "2002"
            ? RealAssetPaths.Consoles.MorrowindXboxBuild()
            : RealAssetPaths.Consoles.MorrowindXboxGotyBuild();
        Assert.SkipWhen(root is null, RealAssetPaths.SkipMessage("The Morrowind Xbox build (" + build + ")"));
        return root;
    }
}
