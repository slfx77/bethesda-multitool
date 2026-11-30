using System.Security.Cryptography;
using BethesdaMultitool.Core.Actors.Dialogue;
using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Media.Audio.Dialogue;
using BethesdaMultitool.Core.Vfs;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Actors.Dialogue;

/// <summary>
///     Bucket-B pins for Oblivion's declared speaker and voice folders on the Steam Oblivion.esm (SHA-256 a26e21ea...).
///     Every number was read outside BMT, from the bytes, by the foundation's bounded readers
///     (TestOutput/foundation-actors-20261130/oblivion-voice-speaker/evidence/records: retail-pins.json and
///     speakers-measure.txt, written by ob_scan.py, ob_speakers.py and bsa_list.py): the C# has to reproduce them
///     through the real loader, the Oblivion dialogue extractor and the voice index. Another master is skipped.
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class OblivionDialogueSpeakersRetailTests
{
    private const string SteamMasterSha256 = "a26e21ea8c3041f8737ffb3a266129dedb7f8a88590625ecfecd5eb7f66b4a70";
    private const uint Ms14ReturnHomeInfo = 0x0001C1CD;
    private const uint TivelaLythandas = 0x000034D3;
    private const uint DarkElf = 0x000191C1;

    /// <summary>The owner's line: MS14ReturnHome response 1 declares Tivela Lythandas, the only actor its file fits.</summary>
    [Fact]
    public async Task Ms14ReturnHomeDeclaresTivelaWhoIsTheOnlyActorHerFileFits()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var esm = RealAssetPaths.Masters.Oblivion();
        var archive = RealAssetPaths.SteamGameFile("Oblivion", @"Data\Oblivion - Voices1.bsa");
        Assert.SkipUnless(esm is not null && archive is not null, RealAssetPaths.SkipMessage("Oblivion voices"));
        Assert.SkipUnless(Sha256Of(esm) == SteamMasterSha256, $"{esm} is not the measured Steam master.");
        var token = TestContext.Current.CancellationToken;
        var records = (await RealAssetEsmCache.LoadAsync(esm, token)).Records;
        Assert.Equal(BethesdaGame.Oblivion, records.Game);

        // Stored: GetIsID TivelaLythandas == 1 (type 0), then GetStage and GetQuestVariable conditions.
        var info = Assert.Single(records.Dialogues, record => record.FormId == Ms14ReturnHomeInfo);
        Assert.Equal(TivelaLythandas, OblivionDialogueSpeakers.MandatorySpeaker(info));
        var voices = OblivionVoiceActors.Read(records, token);
        var tivela = Assert.Single(voices.Actors, actor => actor.FormId == TivelaLythandas);
        Assert.Equal("Tivela Lythandas", tivela.Name);
        Assert.Equal(DarkElf, tivela.RaceFormId);
        Assert.True(tivela.IsFemale);
        // Dark Elf's VNAM names High Elf for both sexes.
        Assert.Equal("High Elf", voices.VoiceFolder(tivela));

        await using var source = BethesdaBrowseSource.Open(ExploreSourcePlanner.Create(archive, token),
            cancellationToken: token);
        var index = DialogueAudioIndex.Create(source.Session.FileSystem.EnumerateFiles("sound/voice/"), token);
        var candidate = Assert.Single(index.Resolve(new("Oblivion.esm", Ms14ReturnHomeInfo, 1)).Candidates);
        Assert.Equal("high elf/f", candidate.VoiceType, ignoreCase: true);
        var result = OblivionDialogueSpeakers.Resolve(voices, candidate, info, "Oblivion.esm", token);
        Assert.Equal(TivelaLythandas, result.DeclaredSpeaker);
        Assert.Equal(TivelaLythandas, Assert.Single(result.Candidates).FormId);
    }

    /// <summary>The master's declarations and every actor's voice folder, as the independent reader counted them.</summary>
    [Fact]
    public async Task DeclarationsAndVoiceFoldersMatchTheIndependentReading()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var esm = RealAssetPaths.Masters.Oblivion();
        Assert.SkipUnless(esm is not null, RealAssetPaths.SkipMessage("Oblivion.esm"));
        Assert.SkipUnless(Sha256Of(esm) == SteamMasterSha256, $"{esm} is not the measured Steam master.");
        var token = TestContext.Current.CancellationToken;
        var records = (await RealAssetEsmCache.LoadAsync(esm, token)).Records;

        Assert.Equal(19278, records.Dialogues.Count);
        // 45 INFOs store only 20-byte CTDT conditions, which the extractor does not read: they declare nobody here.
        Assert.Equal(13909, records.Dialogues.Count(info => OblivionDialogueSpeakers.MandatorySpeaker(info) is not null));
        var voices = OblivionVoiceActors.Read(records, token);
        Assert.Equal(2482, voices.Actors.Count);
        Assert.Equal(15, voices.Races.Count);
        var census = voices.Actors
            .GroupBy(actor => voices.VoiceFolder(actor) is { } folder ? $"{folder}/{(actor.IsFemale ? "f" : "m")}" : "none")
            .ToDictionary(group => group.Key, group => group.Count());
        Assert.Equal(new Dictionary<string, int>
        {
            ["Argonian/f"] = 80, ["Argonian/m"] = 126, ["Breton/m"] = 165, ["Dark Seducer/f"] = 76,
            ["Dark Seducer/m"] = 13, ["Dremora/f"] = 1, ["Dremora/m"] = 100, ["Golden Saint/f"] = 52,
            ["Golden Saint/m"] = 11, ["High Elf/f"] = 212, ["High Elf/m"] = 313, ["Imperial/f"] = 236,
            ["Imperial/m"] = 677, ["Nord/f"] = 70, ["Nord/m"] = 211, ["Redguard/f"] = 50, ["Redguard/m"] = 83,
            ["Sheogorath/m"] = 3, ["none"] = 3
        }, census);
    }

    /// <summary>
    ///     Across the three voice archives, a voiced line's declared actor has a file under her own folder on all but
    ///     the two DASheogorathSpeech lines of DASheogorathVoice (a Dark Elf man by his record, voiced as breton/m).
    /// </summary>
    [Fact]
    public async Task VoicedDeclaredSpeakersStandUnderTheirOwnVoiceFolder()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var esm = RealAssetPaths.Masters.Oblivion();
        string?[] archives =
        [
            RealAssetPaths.SteamGameFile("Oblivion", @"Data\Oblivion - Voices1.bsa"),
            RealAssetPaths.SteamGameFile("Oblivion", @"Data\Oblivion - Voices2.bsa"),
            RealAssetPaths.SteamGameFile("Oblivion", @"Data\DLCShiveringIsles - Voices.bsa")
        ];
        Assert.SkipUnless(esm is not null && archives.All(path => path is not null),
            RealAssetPaths.SkipMessage("Oblivion voices"));
        Assert.SkipUnless(Sha256Of(esm) == SteamMasterSha256, $"{esm} is not the measured Steam master.");
        var token = TestContext.Current.CancellationToken;
        var records = (await RealAssetEsmCache.LoadAsync(esm, token)).Records;
        var voices = OblivionVoiceActors.Read(records, token);
        var actors = voices.Actors.Select(actor => actor.FormId).ToHashSet();

        List<GameFileEntry> entries = [];
        foreach (var archive in archives)
        {
            await using var source = BethesdaBrowseSource.Open(ExploreSourcePlanner.Create(archive!, token),
                cancellationToken: token);
            entries.AddRange(source.Session.FileSystem.EnumerateFiles("sound/voice/"));
        }

        var index = DialogueAudioIndex.Create(entries, token);
        var voiced = 0;
        var fitting = 0;
        foreach (var info in records.Dialogues)
        {
            if (OblivionDialogueSpeakers.MandatorySpeaker(info) is not { } speaker || !actors.Contains(speaker))
            {
                continue;
            }

            var candidates = info.Responses
                .SelectMany(response => index.Resolve(new("Oblivion.esm", info.FormId, response.ResponseNumber)).Candidates)
                .ToList();
            if (candidates.Count == 0)
            {
                continue;
            }

            voiced++;
            if (candidates.Any(candidate =>
                    OblivionDialogueSpeakers.Resolve(voices, candidate, info, "Oblivion.esm", token).DeclaredSpeaker == speaker))
            {
                fitting++;
            }
        }

        Assert.Equal(13874, voiced);
        Assert.Equal(13872, fitting);
    }

    private static string Sha256Of(string path)
    {
        using var stream = File.OpenRead(path);
        return Convert.ToHexString(SHA256.HashData(stream)).ToLowerInvariant();
    }
}
