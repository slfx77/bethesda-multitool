using BethesdaMultitool.Core.Actors.Dialogue;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Quest;
using BethesdaMultitool.Core.Formats.Esm.Script.Conditions;
using BethesdaMultitool.Core.Formats.Esm.Subrecords;
using BethesdaMultitool.Core.Games;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Actors.Dialogue;

/// <summary>
///     The voice types a response is heard in, read from who can say it (owner, 2026-12-08: "The voice types should be
///     detected automatically."): the Dialogue audio box's Find audio keeps only the voice folders these name. Synthetic
///     records only. Near misses walked: an OR of two speakers read as the first speaker's voice alone; the ANAM
///     preferred over the INFO's own GetIsID or GetIsVoiceType naming someone else, and then (December 14) the ANAM
///     dropped beside them, which left 192 New Vegas lines without their file's voice; a template's leftover local voice
///     used under Use Traits; a Target (Run On 1, or type bit 0x02 of the 20-byte layout), global, negative or string
///     condition read as the speaker's; a group with another test read as a restriction; Oblivion's race and sex
///     folders read as voice types.
/// </summary>
public sealed class DialogueVoiceTypesTests
{
    private const ushort GetIsId = 0x48;
    private const ushort GetIsVoiceType = 0x1AB;
    private const ushort GetIsSex = 0x46;

    /// <summary>The fixture's function indices are the games' own, checked by name so a renumbered table fails here.</summary>
    [Theory]
    [InlineData(BethesdaGame.Fallout3)]
    [InlineData(BethesdaGame.FalloutNewVegas)]
    public void TheFunctionIndicesAreTheGamesOwn(BethesdaGame game)
    {
        var table = ConditionFunctionTable.For(game);
        Assert.Equal("GetIsID", table.GetName(GetIsId));
        Assert.Equal("GetIsVoiceType", table.GetName(GetIsVoiceType));
        Assert.Equal("GetIsSex", table.GetName(GetIsSex));
    }

    /// <summary>
    ///     An ANAM speaker on an INFO that tests no speaker itself gives its own voice, in Fallout 3 and New Vegas
    ///     alike; another test (here GetIsSex) leaves it standing.
    /// </summary>
    [Theory]
    [InlineData(BethesdaGame.Fallout3)]
    [InlineData(BethesdaGame.FalloutNewVegas)]
    public void TheAnamSpeakerGivesItsVoice(BethesdaGame game)
    {
        var records = Records() with { Game = game };
        var info = new DialogueRecord { FormId = 0x800, LocalAttribution = new() { SpeakerFormId = 0x900 } };
        var sex = new DialogueCondition { FunctionIndex = GetIsSex, Parameter1 = 0, ComparisonValue = 1 };

        Assert.Equal(["MaleAdult01"], Resolve(records, info));
        Assert.Equal(["MaleAdult01"], Resolve(records, WithAnam(Info([sex]), 0x900)));
    }

    /// <summary>
    ///     Beside the INFO's own GetIsID or GetIsVoiceType, a differing ANAM speaker's voice is one more voice of the line
    ///     (New Vegas's Tops goon line, INFO 00129838: GetIsID VTopsBodyguardGoon2, MaleAdult08; ANAM VTopsAmbushGoon1,
    ///     MaleAdult03; its file in MaleAdult03). A condition whose voice cannot be read establishes nothing, and the
    ///     ANAM's voice does not stand in for it (the Tops Promoter line, INFO 001258B7: GetIsID of a leveled spawn
    ///     point, its file in another voice than its ANAM's).
    /// </summary>
    [Theory]
    [InlineData(BethesdaGame.Fallout3)]
    [InlineData(BethesdaGame.FalloutNewVegas)]
    public void TheAnamVoiceJoinsTheInfosOwnSpeakerTest(BethesdaGame game)
    {
        var records = Records() with { Game = game };

        Assert.Equal(["FemaleAdult01", "MaleAdult01"], Resolve(records, WithAnam(Info([IsActor(0x901)]), 0x900)));
        Assert.Equal(["MaleAdult01", "MaleOld"], Resolve(records, WithAnam(Info([IsVoice(0xA02)]), 0x900)));
        Assert.Empty(Resolve(records, WithAnam(Info([IsActor(0x999)]), 0x900)));
    }

    /// <summary>
    ///     Type bit 0x02 is Run On Target in the 20-byte layout of both games (DialogueConditionRunOnPolicy, read
    ///     through ConditionRunOn as every speaker rule reads it), so such a GetIsID names no speaker.
    /// </summary>
    [Theory]
    [InlineData(BethesdaGame.Fallout3)]
    [InlineData(BethesdaGame.FalloutNewVegas)]
    public void TheLegacyTargetBitNamesNoSpeaker(BethesdaGame game)
    {
        var records = Records() with { Game = game };

        Assert.Empty(Resolve(records, Info([IsActor(0x900) with { Type = 0x02 }])));
        Assert.Equal(["MaleAdult01"], Resolve(records, Info([IsActor(0x900)])));
    }

    /// <summary>
    ///     A line two speakers can say (an OR group) is heard in both their voices, even though the parse filled the
    ///     record-local speaker with the first GetIsID.
    /// </summary>
    [Fact]
    public void AnOrGroupOfSpeakersAllowsEachSpeakersVoice()
    {
        var info = Info([IsActor(0x900) with { Type = 1 }, IsActor(0x901)]) with
        {
            LocalAttribution = new() { SpeakerFormId = 0x900 }
        };

        Assert.Equal(["FemaleAdult01", "MaleAdult01"], Resolve(Records(), info));
    }

    /// <summary>GetIsVoiceType names its voice directly, and mixes with GetIsID inside one OR group.</summary>
    [Fact]
    public void GetIsVoiceTypeNamesItsVoice()
    {
        Assert.Equal(["MaleOld"], Resolve(Records(), Info([IsVoice(0xA02)])));
        Assert.Equal(["MaleAdult01", "MaleOld"],
            Resolve(Records(), Info([IsVoice(0xA02) with { Type = 1 }, IsActor(0x900)])));
    }

    /// <summary>The groups are joined by AND, so the line allows only the voices every restricting group allows.</summary>
    [Fact]
    public void RestrictingGroupsAreIntersected()
    {
        Assert.Equal(["FemaleAdult01"], Resolve(Records(),
            Info([IsActor(0x900) with { Type = 1 }, IsActor(0x901), IsVoice(0xA01)])));
        // Groups that allow no voice in common establish nothing, so Find audio keeps every voice folder.
        Assert.Empty(Resolve(Records(), Info([IsActor(0x900), IsVoice(0xA01)])));
    }

    /// <summary>A group with any other test allows any voice; the other groups still restrict.</summary>
    [Fact]
    public void AGroupWithAnotherTestAllowsAnyVoice()
    {
        var sex = new DialogueCondition { FunctionIndex = GetIsSex, Parameter1 = 1, ComparisonValue = 1 };
        Assert.Empty(Resolve(Records(), Info([IsActor(0x900) with { Type = 1 }, sex])));
        Assert.Equal(["FemaleAdult01"], Resolve(Records(), Info([IsActor(0x900) with { Type = 1 }, sex, IsActor(0x901)])));
    }

    /// <summary>A test that does not read "the speaker is" establishes nothing, nor does a name that cannot be read.</summary>
    [Theory]
    [InlineData("target")]
    [InlineData("global")]
    [InlineData("negative")]
    [InlineData("string")]
    [InlineData("zero")]
    [InlineData("missing-actor")]
    [InlineData("missing-voice")]
    [InlineData("nameless-voice")]
    public void AnUnprovedTestEstablishesNothing(string scenario)
    {
        var records = Records();
        var condition = scenario switch
        {
            "target" => IsActor(0x900) with { RunOn = 1 },
            "global" => IsActor(0x900) with { Type = 4 },
            "negative" => IsActor(0x900) with { ComparisonValue = 0 },
            "string" => IsActor(0x900) with { Parameter1String = "not-a-form-id" },
            "zero" => IsActor(0),
            "missing-actor" => IsActor(0x999),
            "missing-voice" => IsVoice(0xAFF),
            _ => IsVoice(0xA00)
        };
        if (scenario == "nameless-voice") { records.VoiceTypes[0] = records.VoiceTypes[0] with { EditorId = " " }; }

        Assert.Empty(Resolve(records, Info([condition])));
    }

    /// <summary>A GetIsID or GetIsVoiceType the parse kept no condition for leaves the record-local speaker unproved.</summary>
    [Theory]
    [InlineData(GetIsId)]
    [InlineData(GetIsVoiceType)]
    public void AnUnparsedSpeakerTestLeavesTheAnamUnproved(ushort function)
    {
        var info = new DialogueRecord
        {
            FormId = 0x800, LocalAttribution = new() { SpeakerFormId = 0x900 }, ConditionFunctions = [function]
        };

        Assert.Empty(Resolve(Records(), info));
    }

    /// <summary>Under Use Traits the template supplies the voice, not the actor's leftover VTCK; without it, its own.</summary>
    [Theory]
    [InlineData(true, "FemaleAdult01")]
    [InlineData(false, "MaleOld")]
    public void UseTraitsTakesTheTemplatesVoice(bool useTraits, string expected)
    {
        var records = Records();
        records.Npcs.Add(new() { FormId = 0x902, Template = 0x901, VoiceType = 0xA02, Stats = Stats(template: useTraits ? (ushort)1 : (ushort)0) });

        Assert.Equal([expected], Resolve(records, Info([IsActor(0x902)])));
    }

    /// <summary>A creature's template supplies its voice under Use Traits too.</summary>
    [Fact]
    public void ACreatureTemplateSuppliesTheVoice()
    {
        var records = Records();
        records.Creatures.Add(new() { FormId = 0xC00, VoiceType = 0xA03, Stats = Stats() });
        records.Creatures.Add(new() { FormId = 0xC01, Template = 0xC00, VoiceType = 0xA02, Stats = Stats(template: 1) });

        Assert.Equal(["CreatureVoice"], Resolve(records, Info([IsActor(0xC01)])));
        Assert.Equal(["CreatureVoice"], Resolve(records, Info([IsActor(0xC00)])));
    }

    /// <summary>A template chain that cannot be followed establishes nothing rather than the actor's leftover voice.</summary>
    [Theory]
    [InlineData("missing")]
    [InlineData("cycle")]
    [InlineData("missing-flags")]
    public void AnUnprovedTemplateEstablishesNothing(string scenario)
    {
        var records = Records();
        records.Npcs.Add(new()
        {
            FormId = 0x902, VoiceType = 0xA02,
            Template = scenario == "missing" ? 0x999u : scenario == "cycle" ? 0x902u : 0x901u,
            Stats = scenario == "missing-flags" ? null : Stats(template: 1)
        });

        Assert.Empty(Resolve(records, Info([IsActor(0x902)])));
    }

    /// <summary>An NPC_ without a voice takes its race's default voice for its sex; without stats, none.</summary>
    [Theory]
    [InlineData(false, "MaleAdult01")]
    [InlineData(true, "FemaleAdult01")]
    public void AVoicelessNpcTakesItsRacesVoiceForItsSex(bool female, string expected)
    {
        var records = Records();
        records.Races.Add(new() { FormId = 0xB00, MaleVoiceFormId = 0xA00, FemaleVoiceFormId = 0xA01 });
        records.Npcs.Add(new() { FormId = 0x903, Race = 0xB00, Stats = Stats(female) });

        Assert.Equal([expected], Resolve(records, Info([IsActor(0x903)])));
        records.Npcs[^1] = records.Npcs[^1] with { Stats = null };
        Assert.Empty(Resolve(records, Info([IsActor(0x903)])));
    }

    /// <summary>Skyrim keeps the Dialogue tab's former rule: the INFO's voice type, else its speaker's.</summary>
    [Fact]
    public void SkyrimUsesTheInfosVoiceTypeElseItsSpeakers()
    {
        var records = Records() with { Game = BethesdaGame.Skyrim };

        Assert.Equal(["FemaleAdult01"], Resolve(records,
            new DialogueRecord { FormId = 0x800, SpeakerVoiceTypeFormId = 0xA01, SpeakerFormId = 0x900 }));
        Assert.Equal(["MaleAdult01"], Resolve(records, new DialogueRecord { FormId = 0x800, SpeakerFormId = 0x900 }));
        Assert.Empty(Resolve(records, new DialogueRecord { FormId = 0x800, SpeakerFormId = 0x999 }));
    }

    /// <summary>Oblivion's race and sex folders are not read from its records, so it establishes none.</summary>
    [Fact]
    public void OtherGamesEstablishNone()
    {
        var records = Records() with { Game = BethesdaGame.Oblivion };

        Assert.Empty(Resolve(records, Info([IsActor(0x900)]) with { LocalAttribution = new() { SpeakerFormId = 0x900 } }));
    }

    /// <summary>A canceled request stops before the condition walk.</summary>
    [Fact]
    public void CancellationPropagates()
    {
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();

        Assert.Throws<OperationCanceledException>(() =>
            DialogueVoiceTypes.Resolve(Records(), Info([IsActor(0x900)]), cancellation.Token));
    }

    private static IReadOnlyList<string> Resolve(RecordCollection records, DialogueRecord info) =>
        DialogueVoiceTypes.Resolve(records, info, TestContext.Current.CancellationToken);

    private static DialogueRecord Info(List<DialogueCondition> conditions) => new()
    {
        FormId = 0x800, Conditions = conditions, ConditionFunctions = conditions.Select(c => c.FunctionIndex).ToList()
    };

    /// <summary>The INFO with an ANAM speaker in its record-local attribution, as the parse stores it.</summary>
    private static DialogueRecord WithAnam(DialogueRecord info, uint speaker) =>
        info with { LocalAttribution = new() { SpeakerFormId = speaker } };

    private static DialogueCondition IsActor(uint actor) => new()
    {
        FunctionIndex = GetIsId, Parameter1 = actor, ComparisonValue = 1
    };

    private static DialogueCondition IsVoice(uint voice) => new()
    {
        FunctionIndex = GetIsVoiceType, Parameter1 = voice, ComparisonValue = 1
    };

    private static ActorBaseSubrecord Stats(bool female = false, ushort template = 0) =>
        new(female ? 1u : 0, 0, 0, 1, 0, 0, 100, 0, 0, template, 0, false);

    private static RecordCollection Records() => new()
    {
        Game = BethesdaGame.FalloutNewVegas,
        Npcs = [new() { FormId = 0x900, VoiceType = 0xA00, Stats = Stats() },
            new() { FormId = 0x901, VoiceType = 0xA01, Stats = Stats(female: true) }],
        VoiceTypes = [new() { FormId = 0xA00, EditorId = "MaleAdult01" },
            new() { FormId = 0xA01, EditorId = "FemaleAdult01" },
            new() { FormId = 0xA02, EditorId = "MaleOld" },
            new() { FormId = 0xA03, EditorId = "CreatureVoice" }]
    };
}
