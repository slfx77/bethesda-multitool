using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Media.Audio.Dialogue;
using BethesdaMultitool.Tests.Helpers;
using Xunit;
using DialoguePluginIdentity = BethesdaMultitool.Core.Formats.Esm.Parsing.DialoguePluginIdentity;

namespace BethesdaMultitool.Tests.Core.AssetBrowse;

/// <summary>Exercises the normal mounted-source voice index and payload adapter on one original Oblivion line.</summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class OblivionDialogueAudioRetailTests
{
    /// <summary>MS14's original INFO response resolves through the same mount/index/read route used by the audio panel.</summary>
    [Fact]
    public async Task OriginalMs14ResponseResolvesWithItsRaceSexAndLip()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var master = RealAssetPaths.Masters.Oblivion();
        var archive = RealAssetPaths.SteamGameFile("Oblivion", @"Data\Oblivion - Voices1.bsa");
        Assert.SkipUnless(master is not null && archive is not null, RealAssetPaths.SkipMessage("Oblivion voices"));
        var token = TestContext.Current.CancellationToken;
        var plugin = DialoguePluginIdentity.ResolveOwner(master, 0x0001C1CD);
        Assert.Equal("Oblivion.esm", plugin, ignoreCase: true);
        await using var source = BethesdaBrowseSource.Open(ExploreSourcePlanner.Create(archive, token),
            cancellationToken: token);
        var filesystem = source.Session.FileSystem;
        var index = DialogueAudioIndex.Create(filesystem.EnumerateFiles("sound/voice/"), token);
        var resolution = index.Resolve(new(plugin!, 0x0001C1CD, 1, "high elf/f"));
        Assert.Equal(DialogueAudioMatchState.Resolved, resolution.State);
        var candidate = Assert.Single(resolution.Candidates);
        Assert.Equal("sound/voice/oblivion.esm/high elf/f/ms14_ms14returnhome_0001c1cd_1.mp3",
            candidate.Audio.Path.Replace('\\', '/'), ignoreCase: true);
        Assert.Single(candidate.LipCompanions);
        var read = filesystem.TryReadAllBytesBounded(candidate.Audio.Path, DialogueAudioPayload.ReadLimit(candidate.Audio.Path));
        Assert.NotNull(read);
        var prepared = DialogueAudioPayload.Create(candidate.Audio, read, token);
        Assert.Null(prepared.Container);
        Assert.True(prepared.Audio.Span.SequenceEqual(read.Data));
        Assert.InRange(prepared.Audio.Length, 1000, 64 * 1024 * 1024);
    }
}
