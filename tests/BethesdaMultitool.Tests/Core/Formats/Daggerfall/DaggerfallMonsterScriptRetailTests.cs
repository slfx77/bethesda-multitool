using System.Security.Cryptography;
using System.Text;
using BethesdaMultitool.Core.Formats.Classic;
using BethesdaMultitool.Core.Formats.Daggerfall;
using BethesdaMultitool.Core.Formats.Xngine.Bsa;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Daggerfall;

/// <summary>
///     Opt-in (<c>RUN_BUCKET_B=1</c>) checks of Daggerfall's monster animation scripts in every install that ships
///     MONSTER.BSA (Steam's game and its CD copy, both CDs, both 1996 demos): every script walked as FALL.EXE runs it,
///     and the Actors view's clips built from them. The 1995 demos have no MONSTER.BSA and keep the runs of five.
/// </summary>
/// <remarks>
///     The expected walk was printed outside the app on December 17, 2026 by
///     <c>TestOutput/matrix-plan-20261116/DF-MONSTERS/oracle/anc_walk.py</c> (written from FALL.EXE 1.07's runner, not
///     from the C# reader; <c>walk.txt</c> beside it): 379 paths over 60 scripts (174 loop, 56 hold, 149 go on into
///     another state), one canonical line each, the text's SHA-256 below. MONSTER.BSA is the same 27,136 bytes in all
///     six installs.
/// </remarks>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class DaggerfallMonsterScriptRetailTests
{
    private const string Prefix = @"Builds\The Elder Scrolls II - Daggerfall (";
    private const string WalkSha256 = "66a78264f7a21984b79fe49c60460a9ecf7432d6fe68bb0ec0bc4d6c833930f5";

    [Theory]
    [InlineData(@"2026-8-31, Steam - Final)\DF\DAGGER")]
    [InlineData(@"2026-8-31, Steam - Final)\DF\DFCD\DAGGER")]
    [InlineData(@"1996-9-6, PC - Final)\DAGGER")]
    [InlineData(@"1997-6-26, PC - Final)\DAGGER")]
    [InlineData(@"1996-10-21, PC - Demo)\Dag\DAGDEMO")]
    [InlineData(@"1996-11-27, PC - Demo)\DAGLITE")]
    public void EveryScriptWalksAsTheIndependentReaderWalksIt(string install)
    {
        ArgumentNullException.ThrowIfNull(install);
        BucketBTestGuard.SkipUnlessEnabled();
        var data = Arena2(install);

        var bytes = File.ReadAllBytes(Path.Combine(data, DaggerfallMonsterScript.ArchiveName));
        var archive = XnGineBsaParser.TryParse(bytes, DaggerfallMonsterScript.ArchiveName);
        Assert.NotNull(archive);
        var scripts = archive.Entries
            .Where(static entry => entry.Name.EndsWith(".ANC", StringComparison.OrdinalIgnoreCase))
            .OrderBy(static entry => entry.Name, StringComparer.Ordinal)
            .Select(entry => DaggerfallMonsterScript.Parse(
                bytes.AsSpan(checked((int)entry.Offset), entry.Size), entry.Name))
            .ToArray();
        var text = string.Concat(scripts.Select(DaggerfallMonsterScriptText.Lines));
        var paths = scripts.SelectMany(static script => script.States).SelectMany(static state => state.Paths)
            .ToArray();

        Assert.Equal(60, scripts.Length);
        Assert.Equal(379, paths.Length);
        Assert.Equal(174, paths.Count(static path => path.End == DaggerfallMonsterPathEnd.Loop));
        Assert.Equal(56, paths.Count(static path => path.End == DaggerfallMonsterPathEnd.Hold));
        Assert.Equal(149, paths.Count(static path => path.End == DaggerfallMonsterPathEnd.NextState));
        Assert.StartsWith(
            "ASCR0000.ANC 0 0: 0.0 0.1 0.2 0.3 -> loop 0\n" +
            "ASCR0000.ANC 8 0: 5.0 5.1 5.2 5.3!1 5.4 5.5 -> state 48\n" +
            "ASCR0000.ANC 16 0: 10.0 -> loop 0\n" +
            "ASCR0000.ANC 48 0: 5.0 -> hold\n", text, StringComparison.Ordinal);
        Assert.Contains("ASCR0021.ANC 8 2: - -> state 40\n", text, StringComparison.Ordinal);
        Assert.Contains("ASCR0029.ANC 57 0: 23.0 23.1 23.2 23.3 23.4 23.5 23.6 23.7 23.8 22.0 22.1 22.2 22.3 22.4 " +
                        "22.5 22.6 22.7 22.8 -> state 59\n", text, StringComparison.Ordinal);
        Assert.Equal(WalkSha256, Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text))));
    }

    [Theory]
    [InlineData(@"2026-8-31, Steam - Final)\DF\DAGGER")]
    [InlineData(@"1996-9-6, PC - Final)\DAGGER")]
    [InlineData(@"1996-11-27, PC - Demo)\DAGLITE")]
    public void TheRatPlaysItsStatesInEightDirectionsThreeOfThemMirrored(string install)
    {
        ArgumentNullException.ThrowIfNull(install);
        BucketBTestGuard.SkipUnlessEnabled();
        var token = TestContext.Current.CancellationToken;

        var source = DaggerfallCreatureSpriteSource.Open(Arena2(install), "TEXTURE.255", token);

        var catalog = source.Catalog;
        Assert.Equal(["Move", "Melee attack", "Hurt", "Idle"], catalog.Clips.Select(static clip => clip.Label));
        Assert.Contains("TEXTURE.255 records 15 to 19 are in no state of the script.", catalog.Notes);
        Assert.Equal(["toward", "toward-left", "left", "away-left", "away", "away-right", "right", "toward-right"],
            catalog.Directions.Select(static direction => direction.Key));
        var attack = source.LoadClip(1, token);
        Assert.Equal(3, attack.ActionFrame);
        int[] records = [5, 6, 7, 8, 9, 8, 7, 6];
        for (var direction = 0; direction < 8; direction++)
        {
            var run = attack.Runs[direction]!;
            Assert.Equal($"TEXTURE.255 record {records[direction]}", run.Source);
            Assert.Equal(direction > 4, run.Mirrored);
            Assert.Equal(6, run.Frames.Count);
        }

        for (var direction = 5; direction < 8; direction++)
        {
            var stored = attack.Runs[8 - direction]!;
            var mirrored = attack.Runs[direction]!;
            for (var frame = 0; frame < 6; frame++)
            {
                Assert.Equal(stored.Frames[frame].Rgba, mirrored.Frames[frame].Rgba);
            }
        }

        Assert.NotEqual(attack.Runs[0]!.Frames[0].Rgba, attack.Runs[0]!.Frames[3].Rgba);
        Assert.Equal(attack.Runs[0]!.Rate, source.LoadClip(3, token).Runs[0]!.Rate);
    }

    [Fact]
    public void BranchesSplitTransformationAndMissingRecordsAreStated()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var data = Arena2(@"2026-8-31, Steam - Final)\DF\DAGGER");
        var token = TestContext.Current.CancellationToken;

        var fish = DaggerfallCreatureSpriteSource.Open(data, "TEXTURE.266", token);
        Assert.Equal(["Move", "Melee attack 1", "Melee attack 2", "Melee attack 3", "Hurt", "Idle"],
            fish.Catalog.Clips.Select(static clip => clip.Label));
        Assert.Contains(fish.Catalog.Notes,
            static note => note.StartsWith("After an attack is left out", StringComparison.Ordinal));
        Assert.DoesNotContain(fish.Catalog.Notes,
            static note => note.Contains("in no state", StringComparison.Ordinal));
        int?[] strikes = [null, 2, null];
        Assert.Equal(strikes, Enumerable.Range(1, 3).Select(clip => fish.LoadClip(clip, token).ActionFrame));
        Assert.Equal(11, fish.LoadClip(1, token).Runs[0]!.Frames.Count);

        var seducer = DaggerfallCreatureSpriteSource.Open(data, "TEXTURE.284", token);
        Assert.Equal(
            ["Move", "Melee attack", "Hurt", "Spell", "Idle", "Attack, transformed", "Transform, part 1",
                "Transform, part 2", "Move, transformed"],
            seducer.Catalog.Clips.Select(static clip => clip.Label));
        var first = seducer.LoadClip(6, token);
        var second = seducer.LoadClip(7, token);
        Assert.Equal("TEXTURE.284 record 23", first.Runs[0]!.Source);
        Assert.Equal("TEXTURE.284 record 22", second.Runs[0]!.Source);
        Assert.Equal(9, first.Runs[0]!.Frames.Count);
        Assert.NotEqual(first.Runs[0]!.Rate, second.Runs[0]!.Rate);
        Assert.All(first.Runs.Skip(1), static run => Assert.Null(run));
        Assert.Equal(8, seducer.LoadClip(4, token).Runs.Count(static run => run is not null));
        Assert.Equal(3, seducer.LoadClip(5, token).ActionFrame);
    }

    [Fact]
    public void TheOctober1995DemoHasNoScriptsAndKeepsTheRunsOfFive()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var token = TestContext.Current.CancellationToken;

        var source = DaggerfallCreatureSpriteSource.Open(Arena2("1995-10, PC - Demo)"), "TEXTURE.255", token);

        Assert.Equal(5, source.Catalog.Directions.Count);
        Assert.Equal("View 1", source.Catalog.Directions[0].Label);
        Assert.All(source.Catalog.Clips,
            static clip => Assert.StartsWith("Record", clip.Label, StringComparison.Ordinal));
        Assert.Contains(source.Catalog.Notes,
            static note => note.Contains("no animation script", StringComparison.Ordinal));
    }

    private static string Arena2(string install)
    {
        var folder = RealAssetPaths.SampleDirectory(Prefix + install);
        Assert.SkipWhen(folder is null, RealAssetPaths.SkipMessage(Prefix + install));
        return Path.Combine(folder!, "ARENA2");
    }
}
