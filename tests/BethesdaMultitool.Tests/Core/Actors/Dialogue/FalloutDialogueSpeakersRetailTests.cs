using System.Security.Cryptography;
using BethesdaMultitool.Core.Actors.Dialogue;
using BethesdaMultitool.Core.Formats.Esm.Records;
using BethesdaMultitool.Core.Media.Audio.Dialogue;
using BethesdaMultitool.Core.Semantic.LoadOrder;
using BethesdaMultitool.Core.Vfs;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Actors.Dialogue;

/// <summary>
///     The speaker of a line whose GetIsID names a spawn point, on the retail New Vegas master (RUN_BUCKET_B=1). The
///     owner's note of December 9, 2026 on the Tops Promoter's line ("Don't miss The Lonesome Drifter, LIVE at the Aces
///     Theater!"): "shouldn't the audio be automatically selected? At least in the example you provided where it's a
///     unique voice type." INFO 0x001258B7 requires GetIsID VStreetTopsPromoterSpawnPoint02 (0x0012512A), whose traits,
///     inventory and model come from LVLN VarStreetTopsPromoter02 (0x00125131): VStreetTopsPromoter03 (0x00125127,
///     MaleAdult08) and VStreetTopsPromoter04 (0x00125128, MaleAdult01Default). Fallout - Voices1.bsa holds the line in
///     maleadult08 only (sound\voice\falloutnv.esm\maleadult08\vfreeformt_greeting_001258b7_1.ogg, 26,288 bytes). The INFO
///     also stores ANAM VStreetTopsPromoter02 (0x00125126, MaleAdult01Default), read from its subrecords. Read on December
///     14, 2026 with the BMT CLI (show, refs, archive find and inspect). Near miss: ANAM against GetIsID read as
///     ambiguous chose no actor and offered every MaleAdult08 actor (the first run of this class, and the app before).
///     <para>
///         The Tops goon line (INFO 0x00129838, "Don't get too close to Mr. Benny") is an ordinary case of a differing
///         ANAM: its mandatory GetIsID names VTopsBodyguardGoon2 (0x0012901E, MaleAdult08), its ANAM VTopsAmbushGoon1
///         (0x0011750C, MaleAdult03), and Voices1 holds it in maleadult03 only (vmqtops_hello_00129838_1.ogg, 13,021
///         bytes), as 192 such New Vegas lines hold theirs in the ANAM actor's voice and none in the GetIsID actor's
///         only (167 of them ending slides the narrator reads, filed under the slide subject's voice). Near miss:
///         GetIsID overruling ANAM searched MaleAdult08 alone and chose no file.
///     </para>
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class FalloutDialogueSpeakersRetailTests
{
    private const string NewVegasSteamSha256 = "50991d36804b7d1e70df1afd7471b72f0e29d1b456ee2516a9717c002564e7c1";
    private const uint TopsPromoterInfo = 0x001258B7;
    private const uint SpawnPoint = 0x0012512A;
    private const uint PromoterList = 0x00125131;
    private const uint Promoter03 = 0x00125127;
    private const uint Promoter04 = 0x00125128;
    private const uint NamedSpeaker = 0x00125126;
    private const uint GoonInfo = 0x00129838;
    private const uint AmbushGoon = 0x0011750C;

    [Fact]
    public async Task Tops_promoter_line_chooses_the_leveled_actor_with_its_voice()
    {
        var ct = TestContext.Current.CancellationToken;
        var view = await NewVegasViewAsync(ct);

        // The records the rule reads, as the CLI showed them.
        Assert.Equal(PromoterList, view.Records.Npcs.Single(npc => npc.FormId == SpawnPoint).Template);
        Assert.Equal(NamedSpeaker,
            view.Records.Dialogues.Single(record => record.FormId == TopsPromoterInfo).LocalAttribution?.SpeakerFormId);
        Assert.Equal([Promoter03, Promoter04],
            view.Records.LeveledLists.Single(list => list.FormId == PromoterList).Entries.Select(entry => entry.FormId));

        var info = view.Records.Dialogues.Single(record => record.FormId == TopsPromoterInfo);
        var candidate = new DialogueAudioCandidate("FalloutNV.esm", "maleadult08", TopsPromoterInfo, 1,
            new GameFileEntry(@"sound\voice\falloutnv.esm\maleadult08\vfreeformt_greeting_001258b7_1.ogg", 26288,
                "Fallout - Voices1.bsa"), []);
        var result = FalloutDialogueSpeakers.Resolve(view, candidate, info, ct);

        Assert.Equal(Promoter03, result.DeclaredSpeaker);
        Assert.Equal(Promoter03, Assert.Single(result.Candidates).FormId);
        // The spawn point's voice cannot be read, so the line establishes no voice: any voice, not the ANAM's alone.
        Assert.Empty(DialogueVoiceTypes.Resolve(view.Records, info, ct));
    }

    [Fact]
    public async Task Tops_goon_line_is_heard_in_its_anam_actors_voice()
    {
        var ct = TestContext.Current.CancellationToken;
        var view = await NewVegasViewAsync(ct);
        var info = view.Records.Dialogues.Single(record => record.FormId == GoonInfo);
        Assert.Equal(AmbushGoon, info.LocalAttribution?.SpeakerFormId);

        Assert.Equal(["MaleAdult03", "MaleAdult08"], DialogueVoiceTypes.Resolve(view.Records, info, ct),
            StringComparer.OrdinalIgnoreCase);
        var candidate = new DialogueAudioCandidate("FalloutNV.esm", "maleadult03", GoonInfo, 1,
            new GameFileEntry(@"sound\voice\falloutnv.esm\maleadult03\vmqtops_hello_00129838_1.ogg", 13021,
                "Fallout - Voices1.bsa"), []);
        var result = FalloutDialogueSpeakers.Resolve(view, candidate, info, ct);

        Assert.Equal(AmbushGoon, result.DeclaredSpeaker);
        Assert.Equal(AmbushGoon, Assert.Single(result.Candidates).FormId);
    }

    /// <summary>The Steam New Vegas master alone as a selected load order (skipped without it or with another master).</summary>
    private static async Task<LoadOrderSelectionView> NewVegasViewAsync(CancellationToken ct)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var path = RealAssetPaths.Masters.FalloutNv();
        Assert.SkipUnless(path is not null, RealAssetPaths.SkipMessage("FalloutNV.esm"));
        Assert.SkipUnless(await Sha256OfAsync(path, ct) == NewVegasSteamSha256,
            $"{path} is not the measured New Vegas Steam master (SHA-256 {NewVegasSteamSha256}).");
        var loaded = await RealAssetEsmCache.LoadAsync(path, ct);
        var scan = Assert.IsType<EsmRecordScanResult>(loaded.RawResult.EsmRecords);
        var order = PrimaryPluginOrder.Create(path, [], PluginLoadOrder.ReadMasters);
        return LoadOrderSelectionView.FromParsedSources(order, [(order.Entries[0], loaded.Records, scan)]);
    }

    private static async Task<string> Sha256OfAsync(string path, CancellationToken ct)
    {
        await using var stream = new FileStream(path, new FileStreamOptions
        {
            Mode = FileMode.Open,
            Access = FileAccess.Read,
            Share = FileShare.Read,
            Options = FileOptions.Asynchronous | FileOptions.SequentialScan,
            BufferSize = 1 << 20
        });
        return Convert.ToHexStringLower(await SHA256.HashDataAsync(stream, ct));
    }
}
