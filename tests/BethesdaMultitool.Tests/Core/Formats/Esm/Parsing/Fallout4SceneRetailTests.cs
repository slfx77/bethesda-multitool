using System.Security.Cryptography;
using System.Text;
using BethesdaMultitool.CLI.Commands.Dialogue;
using BethesdaMultitool.Core.EsmView.Dialogue;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Dialogue.Scenes;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Esm.Parsing;

/// <summary>
///     F4-SCENE-READ, opt-in (RUN_BUCKET_B=1): the scenes of the installed Fallout4.esm (330,776,576 bytes, SHA-256
///     a3fa1e66...ee1d9, the file every measurement below was taken on). The expected values were printed on November
///     17, 2026 by the package's helper F4-SCENE-READ/scripts/f4_scene_read.py (out/scene-read.txt; the designer's
///     f4_measure.py and f4_rev2.py print the same counts), which reads the file independently of the C# under test:
///     counts, the 0x40 answer 0001DACA, and the Codsworth scene 000A183C cell by cell as the second reader's table
///     (round2-verify section 4) holds it. The printed table is pinned line by line by its first 60 characters, its
///     length and the first 16 hex digits of its SHA-256, so the repository holds no more of the game's text than a
///     line's head; the full lines are in F4-SCENE-READ/out/table-000A183C.txt.
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class Fallout4SceneRetailTests
{
    /// <summary>The Codsworth scene's 116 lines as the helper printed them (out/pins-000A183C.cs.txt).</summary>
    private static readonly (string Head, int Length, string Sha256Prefix)[] CodsworthLines =
    [
        ("SCEN 000A183C 001_CodsworthPostWarIntro  quest 0001E64E Dial", 93, "E44558EA8F7FFB5A"),
        ("Phase 0", 7, "9CBB4A5808889657"),
        ("  Dialogue, CodsworthAlias: It's... it's REALLY you!  (words", 81, "5933751588F1231A"),
        ("  Package, CodsworthAlias, phases 0..10", 39, "730E042C9C25B997"),
        ("Phase 1  The World", 18, "2785FD68E5CD1191"),
        ("  Player Dialogue, CodsworthAlias", 33, "EE55001D4D7283B8"),
        ("    Positive  \"You're Still Here\"", 33, "97AB5D7938C5DA8F"),
        ("      You: Codsworth! You're... still here. So... other peop", 91, "2F3A77B5D5FDF382"),
        ("      [M] Well of course I'm still here. Surely you don't th", 277, "587400571A342342"),
        ("      [F] Well of course I'm still here. Surely you don't th", 272, "945DF8F64EF0D609"),
        ("      then phase 2", 18, "ED110CB42A37849A"),
        ("    Negative  \"Everything's Dead\"", 33, "CE7CA6F8558F713A"),
        ("      You [M]: My God... they did it. Those bastards really ", 88, "C528DBF09CA34051"),
        ("      You [F]: My God... they did it. All that fighting, and", 91, "4032B5F2082A4421"),
        ("      [M] \"Everything's dead\"? Ah yes, the garden. The posie", 156, "5092D32A83E3F83E"),
        ("      [F] \"Everything's dead\"? Ah yes, the garden. The posie", 148, "1D78E84BF426021B"),
        ("      then phase 2", 18, "ED110CB42A37849A"),
        ("    Neutral   \"This Isn't Happening\"", 36, "8D2F7B56C8F4B8A8"),
        ("      You: Oh my god... this can't be happening... this isn'", 74, "16D0A1FE2B016F6C"),
        ("      [M] \"Isn't happening\"? What ARE you talking about? My,", 205, "A46ACF9B09408125"),
        ("      [F] \"Isn't happening\"? What ARE you talking about? My,", 198, "074035F39F44DAF2"),
        ("      then phase 2", 18, "ED110CB42A37849A"),
        ("    Question  \"What Happened?\"", 30, "7FB6B8BC50BE729C"),
        ("      You: Codsworth! What happened.... to the world?", 53, "88FF4718FB1E6957"),
        ("      [M] The world, sir? Well, besides our geraniums still ", 252, "6036A353A124A755"),
        ("      [F] The world, mum? Well, besides our geraniums still ", 249, "E5B245DCBE216BD2"),
        ("      then phase 2", 18, "ED110CB42A37849A"),
        ("Phase 2  My Spouse", 18, "A7B8692233D770E9"),
        ("  Player Dialogue, CodsworthAlias", 33, "EE55001D4D7283B8"),
        ("    Positive  \"A Better Place\"", 30, "90C751F54E041223"),
        ("      You [M]: She's... in a better place.  (DNAM 000A51A7 s", 70, "7B45D5D4B8B0B34B"),
        ("      You [F]: He's... in a better place.  (DNAM 000A51A8 st", 69, "1BE664313D89560E"),
        ("      (no answer), then phase 3", 31, "1412C524D6138577"),
        ("    Negative  [M] \"They Killed Her\" / [F] \"They Killed Him\"", 59, "4CA5311FEB2B9347"),
        ("      You [M]: They...they killed her.  (DNAM 000A5199 store", 66, "992245E373849445"),
        ("      You [F]: They...they killed him.  (DNAM 000A519A store", 66, "6866E20EF7D9E72F"),
        ("      (no answer), then phase 3", 31, "1412C524D6138577"),
        ("    Neutral   [M] \"She Can't Be Dead\" / [F] \"He Can't Be Dea", 62, "A7B3A4DFDEB28339"),
        ("      You [M]: She can't be dead... she can't be... I'm in a", 91, "B0CB697EFEBF6E7F"),
        ("      You [F]: He can't be dead... he can't be... I'm in a d", 89, "F5253D900A1D1DF7"),
        ("      (no answer), then phase 3", 31, "1412C524D6138577"),
        ("    Question  [M] \"Wife's Killers?\" / [F] \"Husband's Killers", 62, "18708D28671234B9"),
        ("      You [M]: They came into the Vault... Maybe you saw the", 96, "85429C5EE5D97691"),
        ("      You [F]: They came into the Vault... Maybe you saw the", 100, "4A8D658DB7E26C8D"),
        ("      [M] Only Ms. Rosa's boy, running around in his Hallowe", 277, "8B9D75B35DB01664"),
        ("      [F] Only Ms. Rosa's boy, running around in his Hallowe", 248, "7069A35A877F2689"),
        ("      asks again (TSCE 000A183C INTV 2)", 39, "D1F1442375E95994"),
        ("Phase 3", 7, "A8738BD5E3064629"),
        ("  Dialogue, CodsworthAlias", 26, "7EE02DCD10E89EDE"),
        ("    [M] Sir... these things you're saying. These... terrible", 298, "8C613C1E6E553092"),
        ("    [F] Mum... these things you're saying. These... terrible", 298, "1C7AD29313061DF4"),
        ("Phase 4  Shaun", 14, "A583F16623A73E90"),
        ("  Player Dialogue, CodsworthAlias", 33, "EE55001D4D7283B8"),
        ("    Positive  [M] \"He's Been Kidnapped\" / [F] \"Shaun's Been ", 70, "6886A340D09DFC0B"),
        ("      You [M]: Shaun's been kidnapped. But I'm going to find", 95, "511A7A434C304971"),
        ("      You [F]: Shaun's been kidnapped. But I'm going to find", 96, "796B123440DEFADE"),
        ("      (no answer), then phase 5", 31, "2D1AB313A2CDD2D7"),
        ("    Negative  \"They stole him\"", 30, "43D203D23311EC83"),
        ("      You [M]: He's gone, goddamn it! Someone took him! They", 74, "D7E0B820160B6966"),
        ("      You [F]: He's gone, goddamn it! Someone took him! They", 75, "4C80D355FBA1F5C2"),
        ("      (no answer), then phase 5", 31, "2D1AB313A2CDD2D7"),
        ("    Neutral   \"Nothing Makes Sense\"", 35, "A4F0364E62728909"),
        ("      You [M]: It's doesn't make sense. There's just no reas", 91, "AF4D9B81E42BE618"),
        ("      You [F]: It's doesn't make sense. There's just no reas", 92, "4BD24C718DDBF699"),
        ("      (no answer), then phase 5", 31, "2D1AB313A2CDD2D7"),
        ("    Question  \"Have You Seen Shaun?\"", 36, "02C94DF890B3AF84"),
        ("      You: Codsworth... listen to me carefully... have you s", 89, "65358E4B9B2CC414"),
        ("      [M] Why, the missus had him last, remember? Perhaps sh", 162, "4F8D499A5A696C76"),
        ("      [F] Why, sir had him last, remember? Perhaps he's gone", 153, "8BE6C075762E5EF6"),
        ("      asks again (TSCE 000A183C INTV 4)", 39, "32CB0DBAE397421F"),
        ("Phase 5", 7, "03783AD50F326F2C"),
        ("  Dialogue, CodsworthAlias: It's worse than I thought. Hmm h", 173, "0775837060B8BAE0"),
        ("Phase 6", 7, "8CCEADB3A518E353"),
        ("  Player Dialogue, CodsworthAlias", 33, "EE55001D4D7283B8"),
        ("    Positive  \"I Feel Fine\"", 27, "82C17AE1AC1CF9AB"),
        ("      You: Doesn't matter how long it's been. I feel fine.", 58, "2118C9232EC5BF59"),
        ("      (no answer), then phase 7", 31, "216C55F51E5DBBF3"),
        ("    Negative  \"Answer Me\"", 25, "36CF0FB7FE019D14"),
        ("      You: Goddamn it, tell me what's going on! 200 years...", 75, "1152E5BE2402B8F6"),
        ("      (no answer), then phase 7", 31, "216C55F51E5DBBF3"),
        ("    Neutral   \"That's Impossible\"", 33, "8EDDA44AB929C41F"),
        ("      You: No. No, that's not possible. I wasn't out for tha", 86, "68CEA033818B5FCB"),
        ("      (no answer), then phase 7", 31, "216C55F51E5DBBF3"),
        ("    Question  \"200 Years?\"", 26, "CA805D887A79B41F"),
        ("      You: 200 Years? What? Are you...?", 39, "A9E54B01607FC445"),
        ("      (no answer), then phase 7", 31, "216C55F51E5DBBF3"),
        ("Phase 7", 7, "2155CF7ABEC70978"),
        ("  Dialogue, CodsworthAlias", 26, "7EE02DCD10E89EDE"),
        ("    [M] A bit over 210 actually, sir. Give or take a little ", 246, "7179E91B227C293A"),
        ("    [F] A bit over 210 actually, mum. Give or take a little ", 246, "1376AB57B720B9F0"),
        ("Phase 8  Snacks", 15, "15CD066F3BB9D83B"),
        ("  Player Dialogue, CodsworthAlias", 33, "EE55001D4D7283B8"),
        ("    Positive  \"Get Food\"", 24, "735A02FB90EB2F90"),
        ("      You: What? Food? Yeah, sure... I... I need a minute to", 69, "F61FC8367EFDD16C"),
        ("      Then I'll be right back!  (words of 0002320A, shared)", 59, "6B1C8DEA4D466EDD"),
        ("      then phase 9", 18, "540C82288E86EDCD"),
        ("    Negative  \"No Food\"", 23, "A5D5BEB116ABD130"),
        ("      You: What? No! I need help Codsworth, not food!", 53, "45DB0CB6C4E415F2"),
        ("      [M] Sir, I've been thinking. If something is amiss... ", 121, "267A2041895EDF1B"),
        ("      [F] Mum, I've been thinking. If something is amiss... ", 121, "20ABB8061984DD0B"),
        ("      ends this scene and starts 000A183D 003_CodsworthAfter", 64, "BB12A12678EDA293"),
        ("    Neutral   \"I Don't Know\"", 28, "7724662BCDB8AF77"),
        ("      You: A snack? I... I don't know... I'm not sure of any", 78, "71D4AC0CFA2146EF"),
        ("      Then I'll be right back!  (words of 0002320A, shared)", 59, "6B1C8DEA4D466EDD"),
        ("      then phase 9", 18, "540C82288E86EDCD"),
        ("    Question  \"You okay?\"  speech challenge level 4", 51, "2A4A48F249203739"),
        ("      You: Codsworth, you're acting... a little bit weird. W", 72, "EACF9F9BFC0CCA0A"),
        ("      if GetSpeechChallengeSuccessLevel == 1: I... I...  (wo", 84, "D712D02DC783607F"),
        ("      ends this scene and starts 0001E650 005_CodsworthPostW", 77, "B3BAEAA028402568"),
        ("      [M] All right, you caught me, sir. The refrigerator's ", 263, "4BD8C53CB4F8DB72"),
        ("      [F] All right, you caught me, mum. The refrigerator's ", 263, "5758F9A1C9BA7A72"),
        ("      asks again (TSCE 000A183C INTV 8)", 39, "325BD81F844693C5"),
        ("Phase 9", 7, "5520FAD47830A188"),
        ("  Start Scene: 00023CBA 002_CodsworthPostWarFetchFoodScene", 58, "52255B29F5E6B35D"),
        ("If the player walks away (phase 10)", 35, "C66102CE09C88F55"),
        ("  Dialogue, CodsworthAlias: Leaving? So soon? Was it somethi", 82, "78DFDB209AEC30EE"),
    ];

    /// <summary>
    ///     The INFOs of each Player Dialogue action's slot topics of 000A183C, by start phase, in slot order (PTOP NTOP
    ///     NETO QTOP, then NPOT NNGT NNUT NQUT); static fields, not array literals at the call sites (CA1861).
    /// </summary>
    private static readonly (uint Phase, uint[][] Player, uint[][] Npc)[] CodsworthSlots =
    [
        (1, [[0x000A5198], [0x000A51AC, 0x000B92F7], [0x000A51A6], [0x000A519E]],
            [[0x00056895, 0x00056896], [0x000A519F, 0x000A51A0], [0x000A51B3, 0x000A51B4], [0x000A51A3, 0x000A51A4]]),
        (2, [[0x00056867, 0x00056868], [0x00056878, 0x0005687A], [0x000A51AA, 0x000A51AB], [0x000A519C, 0x000A519D]],
            [[], [], [], [0x000A51B1, 0x000A51B2]]),
        (4, [[0x000A5197, 0x000B81A3], [0x000A51A9, 0x000B81A1], [0x000A51A5, 0x000B81A2], [0x000A519B]],
            [[], [], [], [0x000A51A1, 0x000A51A2]]),
        (6, [[0x000A17FF], [0x000A17F7], [0x000A1821], [0x000A1814]], [[], [], [], []]),
        (8, [[0x000A17F6], [0x000A1820], [0x000A1813], [0x000A1807]],
            [[0x000A1808], [0x000A1830, 0x000A1831], [0x000A180F], [0x000A182F, 0x000A17FE, 0x000A7355]])
    ];

    /// <summary>The INFOs of 000A183C that start a scene: INFO, TSCE, INTV (null when not stored).</summary>
    private static readonly (uint Info, uint Scene, uint? Phase)[] CodsworthStarts =
    [
        (0x000A51B1, 0x000A183C, 2), (0x000A51A1, 0x000A183C, 4), (0x000A17FE, 0x000A183C, 8),
        (0x000A1830, 0x000A183D, null), (0x000A182F, 0x0001E650, null)
    ];

    /// <summary>The negative option of 0000583D phase 1 (out/table-0000583D.txt lines 28 to 31).</summary>
    private static readonly (string Head, int Length, string Sha256Prefix)[] EndsRunningSceneSlot =
    [
        ("    Negative  \"No\"", 18, "03B956478722E82D"),
        ("      You: No. Not human at all.", 32, "0520991FD2474F8F"),
        ("      I knew it! Get away from my stall, you synth. We don't", 86, "228344BB7D93BAD1"),
        ("      Ends the running scene (the line's flag; what the game", 83, "8AAE62F4CDC26ED9"),
    ];

    /// <summary>
    ///     The counts (design measurements M[1], M[4], M[6], R2[M1], the reviewer's rv_e40.txt; re-measured by
    ///     f4_scene_read.py [C1] to [C6]): 3,568 scenes, 1,419 with a Player Dialogue action, 2,422 such actions;
    ///     15,974 phases, 216 walk-away; 554 phases where two or more speaking actions start; 4,150 groups, 21,155
    ///     members, 3,841 Do All Before Repeating, 2,609 force random; 2,512 INFOs with 0x40; 6,958 with DNAM, 6,113
    ///     of them without NAM1 text. Near misses: the Revision 1 four-byte phase flags (0 walk-away); a reader without
    ///     the closing ANAM (twice the actions); the gate missing (no scenes, no Fallout 4 INFO data).
    /// </summary>
    [Fact]
    public async Task Fallout4Esm_SceneAndInfoCounts()
    {
        var records = await LoadAsync();

        Assert.Equal(78087, records.Dialogues.Count(info => info.Fallout4 is not null));
        Assert.Equal(3568, records.Scenes.Count);
        Assert.Equal(1419, records.Scenes.Count(scene => scene.Actions.Any(IsPlayerDialogue)));
        Assert.Equal(2422, records.Scenes.Sum(scene => scene.Actions.Count(IsPlayerDialogue)));
        Assert.Equal(15974, records.Scenes.Sum(scene => scene.Phases.Count));
        Assert.Equal(216, records.Scenes.Sum(scene => scene.Phases.Count(phase => phase.IsWalkAway)));
        Assert.Equal(554, records.Scenes.Sum(scene => scene.Actions
            .Where(action => action.Type is SceneActionType.Dialogue or SceneActionType.PlayerDialogue or
                SceneActionType.NpcResponse)
            .GroupBy(action => action.StartPhase ?? 0)
            .Count(block => block.Count() >= 2 && block.Key < (uint)scene.Phases.Count)));

        var groups = records.Dialogues.Where(info => info.Fallout4!.IsGroup).ToList();
        Assert.Equal(4150, groups.Count);
        Assert.Equal(21155, records.Dialogues.Count(info => info.Fallout4!.GroupFormId is not null));
        Assert.Equal(3841, groups.Count(info => Fallout4InfoFlags.IsDoAllBeforeRepeatingGroup(info.Fallout4!)));
        Assert.Equal(2609, groups.Count(info =>
            Fallout4InfoFlags.Has(info.Fallout4!.Flags, Fallout4InfoFlags.GroupForceRandom)));
        Assert.Equal(2512, records.Dialogues.Count(info => Fallout4InfoFlags.EndsRunningScene(info.Fallout4!)));
        Assert.Equal(6958, records.Dialogues.Count(info => info.SharedInfoFormId is not null));
        Assert.Equal(6113, records.Dialogues.Count(info => info.SharedInfoFormId is not null &&
                                                           !info.Responses.Any(response =>
                                                               !string.IsNullOrWhiteSpace(response.Text))));
    }

    /// <summary>
    ///     The 0x40 answer of the design (R2[M2]): INFO 0001DACA, the only INFO of the NNGT topic 0001DA29 of scene
    ///     0000583D's Player Dialogue action at phase 1, stores ENAM 0x0040 and no TSCE, and the table prints the 0x40
    ///     line in place of "then phase 2" under it. Near miss: "then phase 2".
    /// </summary>
    [Fact]
    public async Task Scene0000583D_PrintsTheEndRunningSceneLine()
    {
        var records = await LoadAsync();

        var info = Assert.Single(records.Dialogues, line => line.FormId == 0x0001DACA);
        Assert.Equal((ushort)0x0040, info.Fallout4!.Flags);
        Assert.Null(info.Fallout4.StartSceneFormId);
        var scene = Assert.Single(records.Scenes, candidate => candidate.FormId == 0x0000583D);
        var action = Assert.Single(scene.Actions,
            candidate => candidate.Type == SceneActionType.PlayerDialogue && candidate.StartPhase == 1);
        Assert.Equal(0x0001DA29u, action.NpcTopicFormIds[1]);
        Assert.Equal(0x0001DA29u, info.TopicFormId);

        var lines = DialogueSceneCommand.Lines(records, "0000583D", out var found);
        Assert.True(found);
        var phase1 = IndexOf(lines, "Phase 1  synth question loop", 0);
        var negative = IndexOf(lines, "    Negative  \"No\"", phase1);
        AssertPinned(EndsRunningSceneSlot, [.. lines.Skip(negative).Take(EndsRunningSceneSlot.Length)]);
        Assert.Equal("      " + DialogueSceneCommand.EndsRunningSceneLine, lines[negative + 3]);
    }

    /// <summary>
    ///     The Codsworth scene 000A183C cell by cell (round2-verify section 4, f4_scene_read.py [K]): FNAM 0x1024
    ///     (bit 5 set), 002's FNAM 0x10 (bit 5 clear); 11 phases, phase 10 flags 0x05 (walk-away); 12 actions,
    ///     Dialogue at 0, 3, 5, 7, 10, Player Dialogue at 1, 2, 4, 6, 8, Start Scene at 9 naming 00023CBA, Package
    ///     0..10, all on alias 0 CodsworthAlias; the slot INFOs of each Player Dialogue action; the empty NPC slots of
    ///     phases 2 and 4 (positive, negative, neutral) and 6 (all four); INTV 2, 4, 8; TSCE 000A183D and 0001E650;
    ///     INCC 4 on 000A1807; no INFO of the scene with 0x40, 0x80 or 0x400; then the printed table, all 116 lines.
    ///     Near misses: the actions renumbered by phase; NETO read as negative; one version of a sex pair.
    /// </summary>
    [Fact]
    public async Task Codsworth000A183C_CellByCell_AndItsTable()
    {
        var records = await LoadAsync();
        var scene = Assert.Single(records.Scenes, candidate => candidate.FormId == 0x000A183C);
        var fetchFood = Assert.Single(records.Scenes, candidate => candidate.FormId == 0x00023CBA);

        Assert.Equal("001_CodsworthPostWarIntro", scene.EditorId);
        Assert.Equal(0x0001E64Eu, scene.QuestFormId);
        Assert.Equal(0x1024u, scene.Flags);
        Assert.True(scene.IsPlayerDialogueScene);
        Assert.Equal(0x10u, fetchFood.Flags);
        Assert.False(fetchFood.IsPlayerDialogueScene);
        Assert.Equal(11, scene.Phases.Count);
        Assert.Equal(["", "The World", "My Spouse", "", "Shaun", "", "", "", "Snacks", "", ""],
            scene.Phases.Select(phase => phase.Name ?? ""));
        Assert.Equal([0u, 0u, 0u, 0u, 0u, 0u, 0u, 0u, 0u, 0u, 5u], scene.Phases.Select(phase => phase.Flags));

        Assert.Equal(12, scene.Actions.Count);
        Assert.All(scene.Actions, action => Assert.Equal("CodsworthAlias", action.AliasName));
        Assert.Equal(
            [
                (SceneActionType.Dialogue, 5u, 2u), (SceneActionType.Dialogue, 0u, 3u),
                (SceneActionType.PlayerDialogue, 6u, 4u), (SceneActionType.PlayerDialogue, 8u, 5u),
                (SceneActionType.Dialogue, 7u, 6u), (SceneActionType.StartScene, 9u, 7u),
                (SceneActionType.Dialogue, 10u, 8u), (SceneActionType.PlayerDialogue, 1u, 9u),
                (SceneActionType.PlayerDialogue, 2u, 10u), (SceneActionType.Dialogue, 3u, 11u),
                (SceneActionType.PlayerDialogue, 4u, 12u), (SceneActionType.Package, 0u, 13u)
            ],
            scene.Actions.Select(action => (action.Type, action.StartPhase!.Value, action.StoredIndex!.Value)));
        Assert.Equal(10u, scene.Actions[11].EndPhase);
        Assert.Equal([0x00023CBAu], scene.Actions[5].StartSceneFormIds);

        foreach (var (phase, player, npc) in CodsworthSlots)
        {
            AssertSlots(records, scene, phase, player, npc);
        }

        var byId = records.Dialogues.GroupBy(info => info.FormId)
            .ToDictionary(group => group.Key, group => group.First());
        foreach (var (id, scene0, phase) in CodsworthStarts)
        {
            Assert.Equal(scene0, byId[id].Fallout4!.StartSceneFormId);
            Assert.Equal(phase, byId[id].Fallout4!.StartScenePhase);
        }

        Assert.Equal(4u, byId[0x000A1807].Fallout4!.ChallengeLevel);
        var sceneTopics = scene.Actions
            .SelectMany(action => action.PlayerTopicFormIds.Concat(action.NpcTopicFormIds)
                .Append(action.TopicFormId ?? 0))
            .Where(topic => topic != 0)
            .ToHashSet();
        Assert.DoesNotContain(records.Dialogues, info => info.TopicFormId is { } topic &&
                                                         sceneTopics.Contains(topic) &&
                                                         (info.Fallout4!.Flags & 0x04C0) != 0);

        var lines = DialogueSceneCommand.Lines(records, "000A183C", out var found);
        Assert.True(found);
        AssertPinned(CodsworthLines, lines);
        Assert.Equal(lines, DialogueSceneCommand.Lines(records, "001_CodsworthPostWarIntro", out _));
    }

    private static bool IsPlayerDialogue(SceneAction action) => action.Type == SceneActionType.PlayerDialogue;

    private static async Task<RecordCollection> LoadAsync()
    {
        var path = RealAssetPaths.Masters.Fallout4();
        BucketBTestGuard.SkipUnlessEnabled();
        Assert.SkipUnless(path is not null, RealAssetPaths.SkipMessage("Fallout4.esm"));

        // Never disposed: RealAssetEsmCache owns the result and shares it across this collection.
        var result = await RealAssetEsmCache.LoadAsync(path, TestContext.Current.CancellationToken);
        Assert.Equal(BethesdaGame.Fallout4, result.Records.Game);
        return result.Records;
    }

    private static void AssertSlots(RecordCollection records, SceneRecord scene, uint phase, uint[][] player,
        uint[][] npc)
    {
        var action = Assert.Single(scene.Actions,
            candidate => candidate.Type == SceneActionType.PlayerDialogue && candidate.StartPhase == phase);
        for (var slot = 0; slot < 4; slot++)
        {
            Assert.Equal(player[slot], InfosOf(records, action.PlayerTopicFormIds[slot]));
            Assert.Equal(npc[slot], InfosOf(records, action.NpcTopicFormIds[slot]));
        }
    }

    private static uint[] InfosOf(RecordCollection records, uint topic) =>
    [
        .. records.Dialogues.Where(info => info.TopicFormId == topic).OrderBy(info => info.InfoIndex)
            .Select(info => info.FormId)
    ];

    private static int IndexOf(IReadOnlyList<string> lines, string line, int from)
    {
        for (var index = from; index < lines.Count; index++)
        {
            if (lines[index] == line)
            {
                return index;
            }
        }

        Assert.Fail($"No line \"{line}\" from line {from} on.");
        return -1;
    }

    private static void AssertPinned((string Head, int Length, string Sha256Prefix)[] pins,
        IReadOnlyList<string> lines)
    {
        Assert.Equal(pins.Length, lines.Count);
        for (var index = 0; index < pins.Length; index++)
        {
            var line = lines[index];
            var digest = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(line)))[..16];
            Assert.True(
                line.StartsWith(pins[index].Head, StringComparison.Ordinal) && line.Length == pins[index].Length &&
                digest == pins[index].Sha256Prefix,
                $"Line {index + 1} differs from the helper's: \"{line}\" (length {line.Length}, {digest}); expected "
                + $"\"{pins[index].Head}...\" (length {pins[index].Length}, {pins[index].Sha256Prefix}).");
        }
    }
}
