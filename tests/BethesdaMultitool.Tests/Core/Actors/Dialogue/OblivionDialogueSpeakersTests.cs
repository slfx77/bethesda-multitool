using BethesdaMultitool.Core.Actors.Dialogue;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Quest;
using BethesdaMultitool.Core.Media.Audio.Dialogue;
using BethesdaMultitool.Core.Vfs;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Actors.Dialogue;

/// <summary>
///     Oblivion's declared speaker and voice-folder compatibility, synthetic. The races copy Oblivion.esm's VNAM
///     (Dark Elf to High Elf for both sexes; Breton: male 0, female Imperial); each rule has its near miss.
/// </summary>
public sealed class OblivionDialogueSpeakersTests
{
    private const uint Info = 0x0001C1CD;
    private const uint Tivela = 0x000034D3; // Dark Elf woman, as in Oblivion.esm.
    private const uint DarkElfMan = 0x00000900;
    private const uint HighElfWoman = 0x00000901;
    private const uint BretonMan = 0x00000902;
    private const uint BretonWoman = 0x00000903;
    private const uint Player = 0x00000007;
    private const uint DarkElf = 0x000191C1;
    private const uint HighElf = 0x00019204;
    private const uint Breton = 0x000224FC;
    private const uint Imperial = 0x00000907;

    [Fact]
    public void DeclaredSpeakerIsTheOnlyChoiceWhenHerVoiceRaceAndSexGiveTheFolder()
    {
        var result = Resolve(Line(IsId(Tivela)));

        Assert.Equal(Tivela, result.DeclaredSpeaker);
        Assert.Equal(Tivela, Assert.Single(result.Candidates).FormId);
    }

    [Fact]
    public void DeclaredSpeakerOfAnotherVoiceLeavesNoChoiceAndNoFallback()
    {
        // The Dark Elf man has High Elf voices too, but a man's: he never stands in for the declared woman.
        var result = Resolve(Line(IsId(DarkElfMan)));

        Assert.Null(result.DeclaredSpeaker);
        Assert.Empty(result.Candidates);
    }

    [Fact]
    public void WithoutADeclarationEveryActorOfTheFolderIsOfferedAndNoneSelected()
    {
        var result = Resolve(Line());

        Assert.Null(result.DeclaredSpeaker);
        Assert.Equal([Tivela, HighElfWoman], result.Candidates.Select(actor => actor.FormId));
    }

    [Fact]
    public void RunOnTargetGetIsIdNamesTheListenerNotTheSpeaker()
    {
        var target = Resolve(Line(IsId(Player) with { Type = OblivionDialogueSpeakers.RunOnTargetFlag }, IsId(Tivela)));
        Assert.Equal(Tivela, target.DeclaredSpeaker);

        var onlyTarget = Resolve(Line(IsId(Tivela) with { Type = OblivionDialogueSpeakers.RunOnTargetFlag }));
        Assert.Null(onlyTarget.DeclaredSpeaker);
        Assert.Equal(2, onlyTarget.Candidates.Count);
    }

    [Theory]
    [InlineData("or-first")]
    [InlineData("or-last")]
    [InlineData("global")]
    [InlineData("negative")]
    [InlineData("tail")]
    [InlineData("swapped")]
    [InlineData("zero")]
    public void OptionalOrUnprovedConditionsDeclareNobody(string scenario)
    {
        var condition = IsId(Tivela);
        DialogueCondition[] conditions = scenario switch
        {
            "or-first" => [condition with { Type = 0x01 }, IsId(HighElfWoman)],
            "or-last" => [IsId(HighElfWoman) with { Type = 0x01 }, condition],
            "global" => [condition with { Type = 0x04 }],
            "negative" => [condition with { ComparisonValue = 0 }],
            "tail" => [condition with { RunOn = 1 }],
            "swapped" => [condition with { Type = 0x10 }],
            _ => [condition with { Parameter1 = 0 }]
        };

        var result = Resolve(Line(conditions));

        Assert.Null(result.DeclaredSpeaker);
        Assert.Equal(2, result.Candidates.Count);
    }

    [Fact]
    public void TwoDifferentMandatorySpeakersContradictButARepeatedOneStands()
    {
        Assert.Null(OblivionDialogueSpeakers.MandatorySpeaker(Line(IsId(Tivela), IsId(HighElfWoman))));
        Assert.Equal(Tivela, OblivionDialogueSpeakers.MandatorySpeaker(Line(IsId(Tivela), IsId(Tivela))));
    }

    [Fact]
    public void ABretonManKeepsHisOwnVoiceAndABretonWomanTakesAnImperials()
    {
        var voices = Voices();
        Assert.Equal("Breton", voices.VoiceFolder(Actor(voices, BretonMan)));
        Assert.Equal("Imperial", voices.VoiceFolder(Actor(voices, BretonWoman)));

        var imperial = Resolve(Line(IsId(BretonWoman)), Candidate("imperial/f"));
        Assert.Equal(BretonWoman, imperial.DeclaredSpeaker);
        var breton = Resolve(Line(IsId(BretonWoman)), Candidate("breton/f"));
        Assert.Empty(breton.Candidates);
    }

    [Fact]
    public void AnActorWhoseRaceIsNotReadHasNoFolder()
    {
        var voices = new OblivionVoiceActors([new(0x950, "Unknown", null, 0xBAD, true)], Races());
        Assert.Null(voices.VoiceFolder(voices.Actors[0]));
        Assert.Empty(OblivionDialogueSpeakers.Resolve(voices, Candidate(), Line(), "Oblivion.esm",
            TestContext.Current.CancellationToken).Candidates);
    }

    [Theory]
    [InlineData("Other.esp", Info, 1)]
    [InlineData("Oblivion.esm", 0x0001C1CEu, 1)]
    [InlineData("Oblivion.esm", Info, 2)]
    [InlineData(null, Info, 1)]
    public void AFileOfAnotherResponseOffersNoActor(string? owner, uint info, int response)
    {
        var candidate = Candidate() with { OriginalInfoFormId = info, ResponseNumber = (byte)response };
        var result = OblivionDialogueSpeakers.Resolve(Voices(), candidate, Line(IsId(Tivela)), owner,
            TestContext.Current.CancellationToken);

        Assert.Empty(result.Candidates);
        Assert.Null(result.DeclaredSpeaker);
    }

    [Theory]
    [InlineData("high elf")]
    [InlineData("high elf/x")]
    [InlineData("a/high elf/f")]
    [InlineData("/f")]
    public void AVoiceThatIsNotOneRaceAndOneSexOffersNoActor(string voice)
    {
        Assert.Empty(Resolve(Line(IsId(Tivela)), Candidate(voice)).Candidates);
    }

    [Fact]
    public void TheFolderComparisonIgnoresCaseAndTheFileOwnersPluginItsSpelling()
    {
        var result = OblivionDialogueSpeakers.Resolve(Voices(), Candidate("High Elf/F") with { Plugin = "OBLIVION.ESM" },
            Line(IsId(Tivela)), "Oblivion.esm", TestContext.Current.CancellationToken);

        Assert.Equal(Tivela, result.DeclaredSpeaker);
    }

    private static OblivionDialogueSpeakers Resolve(DialogueRecord info, DialogueAudioCandidate? candidate = null) =>
        OblivionDialogueSpeakers.Resolve(Voices(), candidate ?? Candidate(), info, "Oblivion.esm",
            TestContext.Current.CancellationToken);

    private static DialogueAudioCandidate Candidate(string voice = "high elf/f") =>
        new("oblivion.esm", voice, Info, 1,
            new GameFileEntry($"sound/voice/oblivion.esm/{voice}/ms14_ms14returnhome_{Info:x8}_1.mp3", 1,
                "Oblivion - Voices1.bsa"), []);

    private static DialogueRecord Line(params DialogueCondition[] conditions) => new()
    {
        FormId = Info, Responses = [new() { ResponseNumber = 1 }], Conditions = [.. conditions]
    };

    // GetIsID == 1 on the subject, as Oblivion.esm stores INFO 0001C1CD's first condition (type 0, value 1.0).
    private static DialogueCondition IsId(uint actor) => new() { FunctionIndex = 72, Parameter1 = actor, ComparisonValue = 1 };

    private static OblivionVoiceActors.Actor Actor(OblivionVoiceActors voices, uint formId) =>
        voices.Actors.Single(actor => actor.FormId == formId);

    private static OblivionVoiceActors Voices() => new(
    [
        new(Tivela, "TivelaLythandas", "Tivela Lythandas", DarkElf, true),
        new(DarkElfMan, "DarkElfMan", "Dark Elf Man", DarkElf, false),
        new(HighElfWoman, "HighElfWoman", "High Elf Woman", HighElf, true),
        new(BretonMan, "BretonMan", "Breton Man", Breton, false),
        new(BretonWoman, "BretonWoman", "Breton Woman", Breton, true)
    ], Races());

    private static Dictionary<uint, OblivionVoiceActors.Race> Races() => new()
    {
        [DarkElf] = new(DarkElf, "Dark Elf", HighElf, HighElf),
        [HighElf] = new(HighElf, "High Elf", null, null),
        [Breton] = new(Breton, "Breton", 0, Imperial),
        [Imperial] = new(Imperial, "Imperial", null, null)
    };
}
