using BethesdaMultitool.Core.Actors.Dialogue;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Dialogue;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Character;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Quest;
using BethesdaMultitool.Core.Formats.Esm.Records;
using BethesdaMultitool.Core.Formats.Esm.Subrecords;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Media.Audio.Dialogue;
using BethesdaMultitool.Core.Semantic.LoadOrder;
using BethesdaMultitool.Core.Vfs;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Actors.Dialogue;

/// <summary>Original-response ownership and conservative manual speaker choices without rendering.</summary>
public sealed class FalloutDialogueSpeakersTests
{
    [Theory]
    [InlineData(BethesdaGame.Fallout3)]
    [InlineData(BethesdaGame.FalloutNewVegas)]
    public void SharedVoiceOffersManualChoicesWithoutAttributingTheLine(BethesdaGame game)
    {
        var view = View(Records() with { Game = game });
        var result = Resolve(view);
        Assert.Null(result.DeclaredSpeaker);
        Assert.Equal([0x900u, 0x901u], result.Candidates.Select(npc => npc.FormId));
        Assert.All(result.Candidates, npc => Assert.Same(view.Records.Npcs.Single(row => row.FormId == npc.FormId), npc));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void MandatorySpeakerRestrictsChoicesAndCannotFallBackToAnotherMatchingVoice(bool mismatchedVoice)
    {
        var records = Records();
        records.Dialogues[0] = records.Dialogues[0] with { Conditions = [IsActor(0x900)] };
        if (mismatchedVoice) { records.Npcs[0] = records.Npcs[0] with { VoiceType = 0xA01 }; }
        var result = Resolve(View(records));
        if (mismatchedVoice)
        {
            Assert.Empty(result.Candidates);
            Assert.Null(result.DeclaredSpeaker);
        }
        else
        {
            Assert.Equal(0x900u, result.DeclaredSpeaker);
            Assert.Equal(0x900u, Assert.Single(result.Candidates).FormId);
        }
    }

    [Theory]
    [InlineData("or-first")]
    [InlineData("or-last")]
    [InlineData("target")]
    [InlineData("swapped")]
    [InlineData("global")]
    [InlineData("negative")]
    [InlineData("string")]
    [InlineData("topic")]
    public void OptionalOrUnprovedSpeakerAttributionDoesNotNarrowManualChoices(string scenario)
    {
        var records = Records();
        var condition = IsActor(0x900);
        List<DialogueCondition> conditions = scenario switch
        {
            "or-first" => [condition with { Type = 1 }, new() { FunctionIndex = 1 }],
            "or-last" => [new() { FunctionIndex = 1, Type = 1 }, condition],
            "target" => [condition with { RunOn = 1 }],
            "swapped" => [condition with { Type = 0x10 }],
            "global" => [condition with { Type = 4 }],
            "negative" => [condition with { ComparisonValue = 0 }],
            "string" => [condition with { Parameter1String = "not-a-form-id" }],
            _ => []
        };
        records.Dialogues[0] = records.Dialogues[0] with
        {
            Conditions = conditions, SpeakerFormId = 0x900,
            LocalAttribution = new() { SpeakerFormId = scenario == "topic" ? null : 0x900 }
        };
        var result = Resolve(View(records));
        Assert.Null(result.DeclaredSpeaker);
        Assert.Equal(2, result.Candidates.Count);
    }

    [Theory]
    [InlineData("plugin")]
    [InlineData("info")]
    [InlineData("response")]
    [InlineData("path-voice")]
    [InlineData("captured-origin")]
    [InlineData("remapped-response")]
    [InlineData("duplicate-response")]
    [InlineData("foreign-info")]
    public void CandidateMustBelongToTheExactSelectedOriginalResponse(string scenario)
    {
        var records = Records();
        if (scenario == "captured-origin")
        {
            records.Dialogues[0] = records.Dialogues[0] with { AudioSourceInfoFormId = 0x800 };
        }
        if (scenario == "remapped-response")
        {
            records.Dialogues[0] = records.Dialogues[0] with { AudioSourceResponseNumbers = [1] };
        }
        if (scenario == "duplicate-response") { records.Dialogues[0].Responses.Add(new() { ResponseNumber = 1 }); }
        var view = View(records);
        var candidate = scenario switch
        {
            "plugin" => Candidate(plugin: "Other.esm"),
            "info" => Candidate(info: 0x801),
            "response" => Candidate(response: 2),
            "path-voice" => Candidate() with { VoiceType = "OtherVoice" },
            _ => Candidate()
        };
        var info = Assert.Single(view.Records.Dialogues);
        if (scenario == "foreign-info") { info = info with { }; }
        Assert.Empty(FalloutDialogueSpeakers.Resolve(view, candidate, info, TestContext.Current.CancellationToken).Candidates);
    }

    [Fact]
    public void FileLocalAudioIdentitySurvivesASelectedSlotDifferentFromTheFilenameSlot()
    {
        var records = Records();
        var order = PluginLoadOrder.Create(["Earlier.esm", "Master.esm"], false, _ => []);
        var view = LoadOrderSelectionView.FromParsedSources(order,
            [(order.Entries[0], new RecordCollection(), new EsmRecordScanResult()),
             (order.Entries[1], records, Scan(records))]);
        var result = Resolve(view, Candidate(info: 0xAB000800));
        Assert.Equal(0x01000800u, Assert.Single(view.Records.Dialogues).FormId);
        Assert.Equal([0x01000900u, 0x01000901u], result.Candidates.Select(npc => npc.FormId));
    }

    [Fact]
    public void OverridingInfoRetainsTheDefiningPluginsAudioDirectory()
    {
        var master = Records();
        var patch = new RecordCollection { Game = master.Game, Dialogues = [master.Dialogues[0] with { Offset = 160 }] };
        var order = PluginLoadOrder.Create(["Master.esm", "Patch.esp"], false,
            path => Path.GetFileName(path) == "Patch.esp" ? ["Master.esm"] : []);
        var view = LoadOrderSelectionView.FromParsedSources(order,
            [(order.Entries[0], master, Scan(master)), (order.Entries[1], patch, Scan(patch))]);
        Assert.Equal(2, Resolve(view).Candidates.Count);
        Assert.Empty(Resolve(view, Candidate(plugin: "Patch.esp")).Candidates);
    }

    [Fact]
    public void ExplicitLocalAnamWithoutGetIsIdDeclaresTheSpeaker()
    {
        var records = Records();
        records.Dialogues[0] = records.Dialogues[0] with { LocalAttribution = new() { SpeakerFormId = 0x900 } };
        var result = Resolve(View(records));
        Assert.Equal(0x900u, result.DeclaredSpeaker);
        Assert.Equal(0x900u, Assert.Single(result.Candidates).FormId);
    }

    /// <summary>
    ///     A local label conflicting with GetIsID adds a possible speaker and cannot override it: both share the line's
    ///     voice here, so both are offered and neither is chosen. An unparsed GetIsID leaves the speaker unproved.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void LocalLabelCannotOverrideConflictingOrUnparsedGetIsId(bool unparsed)
    {
        var records = Records();
        records.Dialogues[0] = records.Dialogues[0] with
        {
            LocalAttribution = new() { SpeakerFormId = 0x900 }, ConditionFunctions = [72],
            Conditions = unparsed ? [] : [IsActor(0x901)]
        };
        var result = Resolve(View(records));
        Assert.Null(result.DeclaredSpeaker);
        Assert.Equal(2, result.Candidates.Count);
    }

    /// <summary>
    ///     A local ANAM naming another actor than the mandatory GetIsID makes that actor a possible speaker too, and the
    ///     line's voice decides (Records(): 0x900 and 0x901 speak with SharedVoice, 0x902 with OtherVoice). New Vegas's
    ///     Tops goon line (INFO 0x00129838) is the second case: GetIsID VTopsBodyguardGoon2 (MaleAdult08), ANAM
    ///     VTopsAmbushGoon1 (MaleAdult03), its file in MaleAdult03. Near miss (before): any disagreement offered every
    ///     actor of the voice and chose none.
    /// </summary>
    [Theory]
    [InlineData(0x900u, 0x902u, 0x900u)]
    [InlineData(0x902u, 0x900u, 0x900u)]
    [InlineData(0x900u, 0x901u, null)]
    public void AnamNamingAnotherActorThanGetIsIdLetsTheVoiceDecide(uint subject, uint anam, uint? expected)
    {
        var records = Records();
        records.Dialogues[0] = records.Dialogues[0] with
        {
            Conditions = [IsActor(subject)],
            LocalAttribution = new() { SpeakerFormId = anam }
        };
        uint[] offered = expected is { } one ? [one] : [0x900u, 0x901u];
        var result = Resolve(View(records));
        Assert.Equal(expected, result.DeclaredSpeaker);
        Assert.Equal(offered, result.Candidates.Select(npc => npc.FormId));
    }

    [Fact]
    public void SelectedDialogueTreeRetainsTheAdmittedInfoObject()
    {
        var view = View(Records());
        var tree = Assert.IsType<DialogueTreeResult>(view.Records.DialogueTree);
        var row = Assert.Single(Assert.Single(tree.OrphanTopics).InfoChain).Info;
        Assert.Same(Assert.Single(view.Records.Dialogues), row);
        Assert.Equal(2, FalloutDialogueSpeakers.Resolve(view, Candidate(), row,
            TestContext.Current.CancellationToken).Candidates.Count);
    }

    [Theory]
    [InlineData("deleted")]
    [InlineData("duplicate")]
    [InlineData("wrong-type")]
    [InlineData("wrong-offset")]
    [InlineData("unparsed")]
    public void VoiceRequiresAnUnambiguousTypedPhysicalVtypWinner(string scenario)
    {
        var records = Records();
        var scan = Scan(records);
        var voice = scan.MainRecords.FindIndex(header => header.FormId == 0xA00);
        if (scenario == "deleted") { scan.MainRecords[voice] = scan.MainRecords[voice] with { Flags = 0x20 }; }
        if (scenario == "duplicate") { scan.MainRecords.Add(scan.MainRecords[voice]); }
        if (scenario == "wrong-type") { scan.MainRecords[voice] = scan.MainRecords[voice] with { RecordType = "GLOB" }; }
        if (scenario == "wrong-offset") { scan.MainRecords[voice] = scan.MainRecords[voice] with { Offset = 999 }; }
        if (scenario == "unparsed") { records.VoiceTypes.RemoveAt(0); }
        // A generic EDID dictionary is insufficient when its VTYP record is unavailable.
        records.FormIdToEditorId[0xA00] = "SharedVoice";
        Assert.Empty(Resolve(View(records, scan)).Candidates);
    }

    [Fact]
    public void TraitsInheritanceUsesTheTemplateVoiceRatherThanLeftoverLocalVtck()
    {
        var records = Records();
        records.Npcs[0] = records.Npcs[0] with { Template = 0x901, VoiceType = 0xA01, Stats = Stats(template: 1) };
        Assert.Contains(Resolve(View(records)).Candidates, npc => npc.FormId == 0x900);
    }

    [Theory]
    [InlineData("deleted")]
    [InlineData("duplicate")]
    [InlineData("wrong-type")]
    [InlineData("wrong-offset")]
    public void CandidateRequiresItsOwnPhysicalNpcWinner(string scenario)
    {
        var records = Records();
        var scan = Scan(records);
        var actor = scan.MainRecords.FindIndex(header => header.FormId == 0x900);
        if (scenario == "deleted") { scan.MainRecords[actor] = scan.MainRecords[actor] with { Flags = 0x20 }; }
        if (scenario == "duplicate") { scan.MainRecords.Add(scan.MainRecords[actor]); }
        if (scenario == "wrong-type") { scan.MainRecords[actor] = scan.MainRecords[actor] with { RecordType = "CREA" }; }
        if (scenario == "wrong-offset") { scan.MainRecords[actor] = scan.MainRecords[actor] with { Offset = 999 }; }
        Assert.DoesNotContain(Resolve(View(records, scan)).Candidates, npc => npc.FormId == 0x900);
    }

    [Theory]
    [InlineData(0x800u)]
    [InlineData(0xA00u)]
    public void ClampedPhysicalInfoOrVoiceCannotCertifyAnAudioChoice(uint clampedId)
    {
        var original = View(Records());
        var versions = original.Index.Records.Values.SelectMany(identity => identity.Versions)
            .Select(version => version.LoadOrderFormId == clampedId ? version with { WasClamped = true } : version);
        var view = LoadOrderSelectionView.FromSources(original.Order, LoadOrderRecordIndex.Create(original.Order, versions),
            [(original.Order.Entries[0], original.Records)]);
        Assert.Empty(Resolve(view).Candidates);
    }

    [Theory]
    [InlineData("missing")]
    [InlineData("cycle")]
    [InlineData("missing-flags")]
    [InlineData("wrong-offset")]
    public void UnprovedTraitsChainDoesNotUseTheActorsLeftoverVoice(string scenario)
    {
        var records = Records();
        records.Npcs[0] = records.Npcs[0] with
        {
            Template = scenario == "missing" ? 0x999u : scenario == "cycle" ? 0x900u : 0x901u,
            Stats = scenario == "missing-flags" ? null : Stats(template: 1)
        };
        var scan = Scan(records);
        if (scenario == "wrong-offset")
        {
            var parent = scan.MainRecords.FindIndex(header => header.FormId == 0x901);
            scan.MainRecords[parent] = scan.MainRecords[parent] with { Offset = 999 };
        }
        Assert.DoesNotContain(Resolve(View(records, scan)).Candidates, npc => npc.FormId == 0x900);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void RaceDefaultUsesTheEffectiveTraitsSexAndActualVtyp(bool female)
    {
        var records = Records();
        records.Npcs[0] = records.Npcs[0] with { VoiceType = null, Race = 0xB00, Stats = Stats(female: female) };
        records.Races.Add(new()
        {
            FormId = 0xB00, Offset = 300, MaleVoiceFormId = female ? 0xA01u : 0xA00u,
            FemaleVoiceFormId = female ? 0xA00u : 0xA01u
        });
        Assert.Contains(Resolve(View(records)).Candidates, npc => npc.FormId == 0x900);
        records.Npcs[0] = records.Npcs[0] with { Stats = null };
        Assert.DoesNotContain(Resolve(View(records)).Candidates, npc => npc.FormId == 0x900);
    }

    [Fact]
    public void UnparsedRaceWinnerCannotSupplyADefaultVoice()
    {
        var records = Records();
        records.Npcs[0] = records.Npcs[0] with { VoiceType = null, Race = 0xB00, Stats = Stats() };
        records.Races.Add(new() { FormId = 0xB00, Offset = 300, MaleVoiceFormId = 0xA00 });
        var scan = Scan(records);
        records.Races.Clear();
        Assert.DoesNotContain(Resolve(View(records, scan)).Candidates, npc => npc.FormId == 0x900);
    }

    /// <summary>
    ///     New Vegas's Tops Promoter (INFO 0x001258B7): GetIsID names a spawn point whose traits, inventory and model come
    ///     from a leveled list of two actors with different voices. The list's actor with the line's voice is chosen;
    ///     the spawn point itself, whose face the game picks at spawn, is not offered. Near miss (before): no choice.
    /// </summary>
    [Theory]
    [InlineData(0x141)]
    [InlineData(0x16B)]
    public void DeclaredSpawnPointDrawnFromALeveledListChoosesItsActorWithTheLinesVoice(ushort templateFlags)
    {
        var records = SpawnPoint(templateFlags, 0x902, 0x900);
        var result = Resolve(View(records));
        Assert.Equal(0x900u, result.DeclaredSpeaker);
        Assert.Equal(0x900u, Assert.Single(result.Candidates).FormId);
    }

    /// <summary>
    ///     The Tops Promoter line also keeps ANAM VStreetTopsPromoter02, an actor whose voice holds no file of the line: the
    ///     list's actor with the line's voice is still the one chosen. Near miss (the retail master before): read as
    ///     ambiguous, every actor of the voice offered and none chosen.
    /// </summary>
    [Fact]
    public void SpawnPointWithADifferingAnamSpeakerStillChoosesTheListActorWithTheLinesVoice()
    {
        var records = SpawnPoint(0x16B, 0x902, 0x900);
        records.Npcs.Add(new() { FormId = 0x904, Offset = 132, VoiceType = 0xA01 });
        records.Dialogues[0] = records.Dialogues[0] with { LocalAttribution = new() { SpeakerFormId = 0x904 } };
        var result = Resolve(View(records));
        Assert.Equal(0x900u, result.DeclaredSpeaker);
        Assert.Equal(0x900u, Assert.Single(result.Candidates).FormId);
    }

    [Fact]
    public void SpawnPointWithTwoActorsOfTheLinesVoiceOffersBothAndChoosesNone()
    {
        var result = Resolve(View(SpawnPoint(0x141, 0x900, 0x901, 0x902)));
        Assert.Null(result.DeclaredSpeaker);
        Assert.Equal([0x900u, 0x901u], result.Candidates.Select(npc => npc.FormId));
    }

    [Fact]
    public void NestedLeveledListsAreFollowed()
    {
        var records = SpawnPoint(0x141, 0xC01);
        records.LeveledLists.Add(new() { FormId = 0xC01, Offset = 420, ListType = "LVLN", Entries = [new(1, 0x900, 1)] });
        Assert.Equal(0x900u, Resolve(View(records)).DeclaredSpeaker);
    }

    /// <summary>
    ///     A spawn point that takes its traits from the list but keeps its own inventory or skeleton is not drawn as
    ///     any one of the list's actors, so nothing is offered, as before.
    /// </summary>
    [Theory]
    [InlineData(0x001)]
    [InlineData(0x041)]
    [InlineData(0x101)]
    public void SpawnPointKeepingItsOwnInventoryOrModelOffersNoListActor(ushort templateFlags)
    {
        var result = Resolve(View(SpawnPoint(templateFlags, 0x902, 0x900)));
        Assert.Null(result.DeclaredSpeaker);
        Assert.Empty(result.Candidates);
    }

    [Fact]
    public void LeveledListWithoutAPhysicalWinnerOffersNoListActor()
    {
        var records = SpawnPoint(0x141, 0x902, 0x900);
        var scan = Scan(records);
        var list = scan.MainRecords.FindIndex(header => header.FormId == 0xC00);
        scan.MainRecords[list] = scan.MainRecords[list] with { Offset = 999 };
        Assert.Empty(Resolve(View(records, scan)).Candidates);
    }

    [Fact]
    public void CancellationPropagatesBeforeMetadataWork()
    {
        var view = View(Records());
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        Assert.Throws<OperationCanceledException>(() => FalloutDialogueSpeakers.Resolve(view, Candidate(),
            Assert.Single(view.Records.Dialogues), cancellation.Token));
    }

    private static FalloutDialogueSpeakers Resolve(LoadOrderSelectionView view, DialogueAudioCandidate? candidate = null) =>
        FalloutDialogueSpeakers.Resolve(view, candidate ?? Candidate(), Assert.Single(view.Records.Dialogues),
            TestContext.Current.CancellationToken);

    private static DialogueAudioCandidate Candidate(string plugin = "Master.esm", uint info = 0x800, byte response = 1) =>
        new(plugin, "SharedVoice", info, response,
            new GameFileEntry($"sound/voice/{plugin}/SharedVoice/topic_{info:X8}_{response}.ogg", 1, "voices.bsa"), []);

    private static DialogueCondition IsActor(uint actor) => new()
    {
        FunctionIndex = 72, Parameter1 = actor, ComparisonValue = 1
    };

    private static ActorBaseSubrecord Stats(bool female = false, ushort template = 0) =>
        new(female ? 1u : 0, 0, 0, 1, 0, 0, 100, 0, 0, template, 0, false);

    private static RecordCollection Records() => new()
    {
        Game = BethesdaGame.FalloutNewVegas,
        Dialogues = [new() { FormId = 0x800, Offset = 24, Responses = [new() { ResponseNumber = 1 }] }],
        Npcs = [new() { FormId = 0x900, Offset = 48, VoiceType = 0xA00 },
            new() { FormId = 0x901, Offset = 72, VoiceType = 0xA00 },
            new() { FormId = 0x902, Offset = 96, VoiceType = 0xA01 }],
        VoiceTypes = [new() { FormId = 0xA00, Offset = 120, EditorId = "SharedVoice" },
            new() { FormId = 0xA01, Offset = 144, EditorId = "OtherVoice" }]
    };

    /// <summary>
    ///     Records() with spawn point 0x903 (GetIsID of the INFO), templated on leveled list 0xC00 with the given flags,
    ///     the list holding the given entries.
    /// </summary>
    private static RecordCollection SpawnPoint(ushort templateFlags, params uint[] entries)
    {
        var records = Records();
        records.Npcs.Add(new()
        {
            FormId = 0x903,
            Offset = 108,
            VoiceType = 0xA01,
            Template = 0xC00,
            Stats = Stats(template: templateFlags)
        });
        records.LeveledLists.Add(new()
        {
            FormId = 0xC00,
            Offset = 400,
            ListType = "LVLN",
            Entries = [.. entries.Select(id => new LeveledEntry(1, id, 1))]
        });
        records.Dialogues[0] = records.Dialogues[0] with { Conditions = [IsActor(0x903)] };
        return records;
    }

    private static LoadOrderSelectionView View(RecordCollection records, EsmRecordScanResult? scan = null)
    {
        var order = PluginLoadOrder.Create(["Master.esm"], false, _ => []);
        return LoadOrderSelectionView.FromParsedSources(order, [(order.Entries[0], records, scan ?? Scan(records))]);
    }

    private static EsmRecordScanResult Scan(RecordCollection records)
    {
        var scan = new EsmRecordScanResult();
        foreach (var info in records.Dialogues) { scan.MainRecords.Add(new("INFO", 0, 0, info.FormId, info.Offset, false)); }
        foreach (var npc in records.Npcs) { scan.MainRecords.Add(new("NPC_", 0, 0, npc.FormId, npc.Offset, false)); }
        foreach (var voice in records.VoiceTypes) { scan.MainRecords.Add(new("VTYP", 0, 0, voice.FormId, voice.Offset, false)); }
        foreach (var race in records.Races) { scan.MainRecords.Add(new("RACE", 0, 0, race.FormId, race.Offset, false)); }
        foreach (var list in records.LeveledLists)
        {
            scan.MainRecords.Add(new(list.ListType, 0, 0, list.FormId, list.Offset, false));
        }
        return scan;
    }
}
