using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Formats.Esm.RecordModel.Decoding;
using BethesdaMultitool.Core.Formats.Tes3;
using Xunit;
using static BethesdaMultitool.Tests.Core.Formats.Tes3.Tes3Bytes;
using static BethesdaMultitool.Tests.Core.Formats.Tes3.Tes3DialogueFixtures;

namespace BethesdaMultitool.Tests.Core.Formats.Tes3;

/// <summary>
///     The merged Morrowind dialogue (<see cref="Tes3DialogueTreeBuilder" />): topics by name, INFOs by id in PNAM
///     order (the rule measured against the GOTY Xbox master), the Choice steps, journal entries, keywords, and the
///     extractor's typed speaker lookup and Goodbye flag.
/// </summary>
public sealed class Tes3DialogueTreeBuilderTests
{
    private static readonly string[] MergedIds = ["c", "b"];
    private static readonly uint[] MergedFormIds = [0x01000002, 0x01000003];
    private static readonly string[] ChatKeywords = ["latest rumors", "background", "chat"];

    /// <summary>
    ///     Two plugins share "background". Plugin 0: a (PNAM empty), b (PNAM a). Plugin 1: c (PNAM a), b2 (id b,
    ///     PNAM c), a2 (id a, deleted). Worked: [a]; [a, b]; c after a: [a, c, b]; b2 replaces b, after c:
    ///     [a, c, b2]; a2 deletes a: [c, b2]. Near miss: InfoIndex or FormID order ([a, b, c, ...]).
    /// </summary>
    [Fact]
    public void TopicsMergeByNameAndInfosByIdInPnamOrder()
    {
        var view = Tes3DialogueTreeBuilder.Build(
            [Topic(0x00000001, "background"), Topic(0x01000001, "Background")],
            [
                Info(0x00000002, 0x00000001, new Tes3InfoDetail { Id = "a" }),
                Info(0x00000003, 0x00000001, new Tes3InfoDetail { Id = "b", PreviousId = "a" }),
                Info(0x01000002, 0x01000001, new Tes3InfoDetail { Id = "c", PreviousId = "a" }),
                Info(0x01000003, 0x01000001, new Tes3InfoDetail { Id = "b", PreviousId = "c" }),
                Info(0x01000004, 0x01000001, new Tes3InfoDetail { Id = "a", Deleted = true })
            ]);

        var topic = Assert.Single(view.Topics);
        Assert.Equal(0x01000001u, topic.TopicFormId);
        Assert.Equal(MergedIds, topic.InfoChain.Select(node => node.Info.Tes3!.Id));
        Assert.Equal(MergedFormIds, topic.InfoChain.Select(node => node.Info.FormId));
        Assert.Same(topic, view.TopicAliases[0x00000001]);
        Assert.Same(topic, view.FindTopic(0x00000001));
        Assert.Same(topic, view.FindTopic("BACKGROUND"));
        Assert.Equal(2, view.DefinitionCount(topic));
        Assert.Same(view.Topics, view.Tree.OrphanTopics);
    }

    /// <summary>
    ///     Near miss: w (no Choice condition) in a step, or one step per INFO instead of per (topic, n, text).
    /// </summary>
    [Fact]
    public void EachChoiceIsAStepToTheResponsesItsNumberSelects()
    {
        var view = Tes3DialogueTreeBuilder.For(ChoiceFixture());

        var murder = view.FindTopic("murder")!;
        var offer = murder.InfoChain[0];
        Assert.Equal(2, offer.ChoiceTopics.Count);
        var yes = offer.ChoiceTopics[0];
        var no = offer.ChoiceTopics[1];
        Assert.Equal(Tes3DialogueTreeBuilder.FirstChoiceStepFormId, yes.TopicFormId);
        Assert.Equal(Tes3DialogueTreeBuilder.FirstChoiceStepFormId + 1, no.TopicFormId);
        Assert.Equal("Yes", yes.Topic!.FullName);
        Assert.Equal(0x00000012u, Assert.Single(yes.InfoChain).Info.FormId);
        Assert.Equal(0x00000013u, Assert.Single(no.InfoChain).Info.FormId);
        Assert.Equal(2, view.ChoiceSteps.Count);
        Assert.Same(yes, view.FindTopic(Tes3DialogueTreeBuilder.FirstChoiceStepFormId));
    }

    [Fact]
    public void AJournalEntryIsFoundByItsTopicAndIndex()
    {
        var view = Tes3DialogueTreeBuilder.Build(
            [Topic(0x00000030, "MV_DeadTaxman", Tes3DialogType.Journal)],
            [
                Info(0x00000031, 0x00000030, new Tes3InfoDetail { Id = "j10", DispositionOrIndex = 10 }),
                Info(0x00000032, 0x00000030, new Tes3InfoDetail
                {
                    Id = "j20",
                    PreviousId = "j10",
                    DispositionOrIndex = 20
                })
            ]);

        Assert.Equal(0x00000032u, view.FindJournalEntry("mv_deadtaxman", 20)?.Info.FormId);
        Assert.Null(view.FindJournalEntry("mv_deadtaxman", 30));
    }

    /// <summary>
    ///     The line's keywords are Morrowind.exe's marks (rule 21), each topic once, in text order: "latest rumors"
    ///     (loaded first, so "rumors" inside it is not marked), "background" inside "backgrounds" (no word end), and
    ///     the line's own topic "chat". Near miss: the rule before MW-CHOICE-LINKS (whole words, longest first, never
    ///     the own topic) gave "latest rumors" alone.
    /// </summary>
    [Fact]
    public void KeywordsAreTheProgramsMarksInTextOrder()
    {
        var view = Tes3DialogueTreeBuilder.Build(
            [
                Topic(0x00000040, "latest rumors"),
                Topic(0x00000041, "rumors"),
                Topic(0x00000042, "background"),
                Topic(0x00000043, "chat")
            ],
            [
                Info(0x00000050, 0x00000040, new Tes3InfoDetail { Id = "1", Response = "Rumors fly." }),
                Info(0x00000051, 0x00000041, new Tes3InfoDetail { Id = "2", Response = "Nothing." }),
                Info(0x00000052, 0x00000042, new Tes3InfoDetail { Id = "3", Response = "Nothing." }),
                Info(0x00000053, 0x00000043, new Tes3InfoDetail
                {
                    Id = "4",
                    Response = "Ask about the Latest Rumors here, and my backgrounds. A chat?"
                })
            ]);

        var line = view.FindTopic("chat")!.InfoChain[0];
        Assert.Equal(ChatKeywords, line.KeywordTopics.Select(topic => topic.TopicName ?? ""));
        Assert.Equal("rumors", Assert.Single(view.FindTopic("latest rumors")!.InfoChain[0].KeywordTopics).TopicName);
    }

    /// <summary>
    ///     A marked topic with no response in the merged chain is not listed (rule 22: no speaker can answer it);
    ///     the same topic with one response is. Near miss: every mark listed, as the package first did.
    /// </summary>
    [Fact]
    public void AMarkedTopicWithNoResponseIsNotListed()
    {
        var talk = Info(0x00000091, 0x00000090, new Tes3InfoDetail { Id = "t", Response = "Listen to my tale." });

        var without = Tes3DialogueTreeBuilder.Build([Topic(0x00000090, "talk"), Topic(0x00000092, "my tale")],
            [talk]);
        var with = Tes3DialogueTreeBuilder.Build([Topic(0x00000090, "talk"), Topic(0x00000092, "my tale")],
        [
            talk,
            Info(0x00000093, 0x00000092, new Tes3InfoDetail { Id = "m", Response = "Once upon a time." })
        ]);

        Assert.Empty(without.FindTopic("talk")!.InfoChain[0].KeywordTopics);
        Assert.Equal("my tale", Assert.Single(with.FindTopic("talk")!.InfoChain[0].KeywordTopics).TopicName);
    }

    /// <summary>
    ///     The program marks no quest-name INFO (QSTN) and no Voice INFO; the same words in a plain journal INFO are
    ///     marked (the control). Near miss: every INFO marked, as BMT did before.
    /// </summary>
    [Fact]
    public void QuestNameAndVoiceInfosAreNotMarked()
    {
        var view = Tes3DialogueTreeBuilder.Build(
            [
                Topic(0x00000070, "background"),
                Topic(0x00000071, "A1_Quest", Tes3DialogType.Journal),
                Topic(0x00000072, "Hello", Tes3DialogType.Voice)
            ],
            [
                Info(0x00000080, 0x00000070, new Tes3InfoDetail { Id = "b", Response = "Mine." }),
                Info(0x00000081, 0x00000071, new Tes3InfoDetail
                {
                    Id = "n",
                    DialogType = Tes3DialogType.Journal,
                    QuestNamed = true,
                    Response = "A background check"
                }),
                Info(0x00000082, 0x00000071, new Tes3InfoDetail
                {
                    Id = "e",
                    PreviousId = "n",
                    DialogType = Tes3DialogType.Journal,
                    DispositionOrIndex = 10,
                    Response = "I asked about my background."
                }),
                Info(0x00000083, 0x00000072, new Tes3InfoDetail
                {
                    Id = "v",
                    DialogType = Tes3DialogType.Voice,
                    Response = "My background? Hello."
                })
            ]);

        var journal = view.FindTopic("A1_Quest")!.InfoChain;
        Assert.Empty(journal[0].KeywordTopics);
        Assert.Equal("background", Assert.Single(journal[1].KeywordTopics).TopicName);
        Assert.Empty(view.FindTopic("Hello")!.InfoChain[0].KeywordTopics);
    }

    /// <summary>
    ///     The extractor: a speaker resolves in NPC_ and CREA, never in a topic of the same name, and a Goodbye
    ///     command sets the Goodbye flag. Near miss: the parser's untyped id map gives the DIAL's FormID.
    /// </summary>
    [Fact]
    public void TheExtractorResolvesTheSpeakerInActorsAndSetsGoodbye()
    {
        var draft = Tes3DialogueExtractor.BuildInfoDraft(0x00000060, 0x00000061, 0,
        [
            Sub("INAM", Z("7")),
            Sub("ONAM", Z("caius cosades")),
            Sub("NAME", Z("Go.")),
            Sub("BNAM", Z("Goodbye"))
        ]);
        var idsByType = new Dictionary<string, Dictionary<string, uint>>(StringComparer.Ordinal)
        {
            ["DIAL"] = new(StringComparer.OrdinalIgnoreCase) { ["Caius Cosades"] = 0x00000061 },
            ["NPC_"] = new(StringComparer.OrdinalIgnoreCase) { ["caius cosades"] = 0x00000062 }
        };

        var info = Tes3DialogueExtractor.ToRecord(draft, idsByType);

        Assert.Equal(0x00000062u, info.SpeakerFormId);
        Assert.True(info.IsGoodbye);
        Assert.False(info.HasResultScript);
        Assert.Equal("Goodbye", info.Tes3?.ResultText);
    }

    /// <summary>
    ///     An expansion line whose ONAM names an NPC only the master defines gets that speaker in the merged view.
    ///     Near miss: the per-plugin speaker (null: the expansion's own parse had no such NPC).
    /// </summary>
    [Fact]
    public void AnExpansionLineGetsTheMastersSpeaker()
    {
        var records = new RecordCollection
        {
            IsTes3 = true,
            GenericRecords = [Actor(0x00000005)],
            DialogTopics = [Topic(0x00000001, "background"), Topic(0x01000001, "background")],
            Dialogues = [Info(0x01000002, 0x01000001, new Tes3InfoDetail { Id = "e1", Speaker = "fargoth" })]
        };

        var line = Tes3DialogueTreeBuilder.For(records).FindInfo(0x01000002);

        Assert.NotNull(line);
        Assert.Equal(0x00000005u, line.Info.SpeakerFormId);
    }

    /// <summary>
    ///     A master NPC an expansion redefines is one speaker, the last loaded, for both plugins' lines. Near miss: two
    ///     speakers (each plugin's own definition, as each parse resolved it).
    /// </summary>
    [Fact]
    public void ARedefinedNpcIsOneSpeaker()
    {
        var records = new RecordCollection
        {
            IsTes3 = true,
            GenericRecords = [Actor(0x00000005), Actor(0x01000003)],
            DialogTopics = [Topic(0x00000001, "background"), Topic(0x01000001, "background")],
            Dialogues =
            [
                Info(0x00000002, 0x00000001, new Tes3InfoDetail { Id = "m1", Speaker = "fargoth" }) with
                {
                    SpeakerFormId = 0x00000005
                },
                Info(0x01000002, 0x01000001, new Tes3InfoDetail
                {
                    Id = "e1",
                    PreviousId = "m1",
                    Speaker = "fargoth"
                }) with
                {
                    SpeakerFormId = 0x01000003
                }
            ]
        };

        var speakers = Tes3DialogueTreeBuilder.For(records).Topics
            .SelectMany(topic => topic.InfoChain)
            .Select(node => node.Info.SpeakerFormId)
            .Distinct()
            .ToList();

        Assert.Equal(0x01000003u, Assert.Single(speakers));
    }

    /// <summary>
    ///     The tree other readers see (esm reports, dialogue stats) holds no synthetic Choice step; the view the
    ///     Dialogue tab and the CLI twins read keeps both. Near miss: the full view's tree, with 0xFF800000 under x.
    /// </summary>
    [Fact]
    public void TheTreeOtherReadersSeeHoldsNoSyntheticStep()
    {
        var copy = Tes3DialogueTreeBuilder.WithTes3Dialogue(ChoiceFixture());

        Assert.NotNull(copy.DialogueTree);
        Assert.All(copy.DialogueTree.OrphanTopics,
            topic => Assert.All(topic.InfoChain, node => Assert.Empty(node.ChoiceTopics)));
        Assert.Equal(2, Tes3DialogueTreeBuilder.For(copy).ChoiceSteps.Count);
    }

    /// <summary>The draft keeps the strings it always carried and, beside them, the whole stored detail.</summary>
    [Fact]
    public void TheDraftKeepsTheDetail()
    {
        RawSubrecord[] subs = [Sub("INAM", Z("8")), Sub("NAME", Z("Hi."))];

        var draft = Tes3DialogueExtractor.BuildInfoDraft(0x00000070, null, 0, subs);

        Assert.Equal("8", draft.EditorId);
        Assert.Equal("Hi.", draft.ResponseText);
        Assert.Equal("8", draft.Detail.Id);
    }

    private static GenericEsmRecord Actor(uint formId)
    {
        return new GenericEsmRecord
        {
            FormId = formId,
            RecordType = "NPC_",
            EditorId = "fargoth",
            FullName = "Fargoth",
            Tes3 = Tes3RecordData.Empty
        };
    }
}
