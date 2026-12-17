using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Media.Audio.Dialogue;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.AssetBrowse;

/// <summary>
///     Opt-in (<c>RUN_BUCKET_B=1</c>) check of Oblivion Remastered's voice files one folder below race and sex, against
///     an independent Python read of the BSA directories of ObvData\Data (OBR-ALTVOICE oracle/altvoice.py, December 17,
///     2026): 35,151 in altvoice and 8,312 in beggar, and a SHA-256 over their lines plugin|voice|INFO|response.
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", BucketBTestGuard.Category)]
public sealed class OblivionRemasteredVoiceFoldersRetailTests
{
    private const string GameData = @"OblivionRemastered\Content\Dev\ObvData\Data";

    /// <summary>
    ///     The data folder's voice index holds every altvoice and beggar file under its own voice, as the Python read
    ///     lists them; the Arena announcer's line 0004216E response 1 resolves to its race/sex file for imperial/m and
    ///     to its altvoice file for imperial/m/altvoice, whose bytes reach the player as stored.
    /// </summary>
    /// <returns>A task that completes when the index was checked.</returns>
    [Fact]
    public async Task EveryAltvoiceAndBeggarFileIsIndexedUnderItsOwnVoice()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var master = RealAssetPaths.SteamGameFile("Oblivion Remastered", Path.Combine(GameData, "Oblivion.esm"));
        Assert.SkipWhen(master is null, RealAssetPaths.SkipMessage("Oblivion Remastered"));
        var token = TestContext.Current.CancellationToken;
        await using var source = BethesdaBrowseSource.Open(
            ExploreSourcePlanner.Create(Path.GetDirectoryName(master)!, token), cancellationToken: token);
        var filesystem = source.Session.FileSystem;

        var index = DialogueAudioIndex.Create(filesystem.EnumerateFiles("sound/voice/"), token);

        var variants = index.Entries
            .Where(static candidate => candidate.VoiceType.Count(static c => c == '/') == 2).ToList();
        Assert.Equal((35_151, 8_312), (Folder(variants, "altvoice"), Folder(variants, "beggar")));
        var lines = variants.Select(static candidate => string.Format(CultureInfo.InvariantCulture,
                "{0}|{1}|{2:x8}|{3}", candidate.Plugin, candidate.VoiceType, candidate.OriginalInfoFormId,
                candidate.ResponseNumber).ToLowerInvariant()).Order(StringComparer.Ordinal);
        var hash = Convert.ToHexStringLower(SHA256.HashData(
            Encoding.UTF8.GetBytes(string.Concat(lines.Select(static line => line + "\n")))));
        Assert.Equal("a1eb8edad2b963e11fcac8d1d77b8b47cfa0a901d638a01fea7a40076798d17e", hash);

        var identity = new DialogueAudioIdentity("Oblivion.esm", 0x0004216E, 1);
        Assert.EndsWith("/imperial/m/arenaannouncer_announcer_0004216e_1.mp3",
            PathOf(index, identity, "imperial/m"), StringComparison.OrdinalIgnoreCase);
        var alternate = Assert.Single(index.Resolve(identity with { VoiceType = "imperial/m/altvoice" }).Candidates);
        Assert.EndsWith("/imperial/m/altvoice/arenaannouncer_announcer_0004216e_1.mp3",
            alternate.Audio.Path.Replace('\\', '/'), StringComparison.OrdinalIgnoreCase);
        Assert.Empty(alternate.LipCompanions);
        var read = filesystem.TryReadAllBytesBounded(alternate.Audio.Path,
            DialogueAudioPayload.ReadLimit(alternate.Audio.Path));
        Assert.NotNull(read);
        var prepared = DialogueAudioPayload.Create(alternate.Audio, read, token);
        Assert.True(prepared.Audio.Span.SequenceEqual(read.Data));
        Assert.InRange(prepared.Audio.Length, 1_000, 64 * 1024 * 1024);
    }

    private static int Folder(List<DialogueAudioCandidate> variants, string folder)
    {
        return variants.Count(candidate =>
            candidate.VoiceType.EndsWith("/" + folder, StringComparison.OrdinalIgnoreCase));
    }

    private static string PathOf(DialogueAudioIndex index, DialogueAudioIdentity identity, string voice)
    {
        var candidate = Assert.Single(index.Resolve(identity with { VoiceType = voice }).Candidates);
        return candidate.Audio.Path.Replace('\\', '/');
    }
}
