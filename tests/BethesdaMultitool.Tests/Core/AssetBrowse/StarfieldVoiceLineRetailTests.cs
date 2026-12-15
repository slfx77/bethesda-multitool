using BethesdaMultitool.Core.Media.Audio.Dialogue;
using BethesdaMultitool.Core.Vfs;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.AssetBrowse;

/// <summary>
///     The installed game's voice files against its master's lines: the counts come from a Python reader of the
///     archives' name tables and the records' TRDA words, apart from the app (SF-VOICE-LINES oracle/catalog.py).
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class StarfieldVoiceLineRetailTests
{
    /// <summary>
    ///     229,551 of the 244,286 files in the master's own voice folder are lines of the master; 14,735 belong to no
    ///     response. The other five voice folders' 63,166 files need their own plugins, and 1,252 files are named by
    ///     words. "Thank you for listening." is spoken by one voice.
    /// </summary>
    [Fact]
    public async Task TheMastersVoiceFilesMeetTheirLines()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var master = RealAssetPaths.Masters.Starfield();
        Assert.SkipUnless(master is not null, RealAssetPaths.SkipMessage("Starfield.esm"));
        var data = Path.GetDirectoryName(master)!;
        Assert.SkipUnless(new FileInfo(master).Length == 1_457_098_709 &&
            File.Exists(Path.Combine(data, "SFBGS050 - Voices_en.ba2")),
            "Requires the measured Steam master and its voice archives.");
        var token = TestContext.Current.CancellationToken;
        var load = await RealAssetEsmCache.LoadAloneAsync(master, token);
        var owners = DialoguePluginIdentity.ReadOwners(master);
        Assert.Equal(["Starfield.esm"], owners!);

        using var archives = GameFileSystem.OpenDataFolder(data, includeLooseFiles: false);
        var files = archives.EnumerateFiles("sound/voice/").ToArray();
        var rows = DialogueAudioCatalog.Build(files, DialogueAudioCatalog.Records(master, owners!,
            load.Records.Dialogues), ["Starfield.esm"], token);

        Assert.Equal(
        [
            (null, "unparsed-name", 1_252), ("sfbgs003.esm", "unavailable-plugin", 4_461),
            ("sfbgs004.esm", "unavailable-plugin", 532), ("sfbgs00d.esm", "unavailable-plugin", 6_058),
            ("sfbgs050.esm", "unavailable-plugin", 10_271), ("shatteredspace.esm", "unavailable-plugin", 41_844),
            ("starfield.esm", "matched", 229_551), ("starfield.esm", "unmatched-media", 14_735)
        ], rows.GroupBy(static row => (Plugin: row.Plugin?.ToLowerInvariant(), row.State))
            .Select(static group => (group.Key.Plugin, group.Key.State, Count: group.Count()))
            .OrderBy(static group => group.Plugin, StringComparer.Ordinal)
            .ThenBy(static group => group.State, StringComparer.Ordinal));
        var line = Assert.Single(rows, static row => row.OriginalInfoFormId == 0x0022B3FA);
        Assert.Equal(("genericfemale02", 0x005F6E59u, "Thank you for listening."),
            (line.VoiceType, line.MediaId, Assert.Single(line.Matches).Text));
    }
}
