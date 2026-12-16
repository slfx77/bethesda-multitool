using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using BethesdaMultitool.CLI.Commands.Dialogue;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Dialogue.Scenes;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Esm.RecordModel;

/// <summary>
///     Fallout 76's master as the app reads it, against a reader of its own (Python over SeventySix.esm and the English
///     tables of SeventySix - Localization.ba2, 2026-12-15): every record but the placed ones with its type, EditorID
///     and name, every topic, every INFO with its topic, speaker, shared INFO, prompt and lines, and every scene. The
///     numbers are those of one version of the master, so another version skips the test.
/// </summary>
[Trait("Category", TestCategories.BucketB)]
[Collection(SequentialIntegrationGroup.Name)]
public sealed class Fallout76MasterRetailTests
{
    private const long MeasuredLength = 944_844_151;

    /// <summary>
    ///     The records: 500,132 of 172 types, 92,753 with a name. The object templates of actors, weapons and armor
    ///     have names of their own (3,709, 3,742 and 2,004), which are not the record's. One more record, the image
    ///     space modifier 003B73F2, stores its name as text ("Sepia") and not as a string id; it reads as unnamed.
    /// </summary>
    [Fact]
    public async Task Records_AreTheMasters()
    {
        var records = (await LoadAsync()).GenericRecords;

        Assert.Equal(500_132, records.Count);
        Assert.Equal(92_753, records.Count(record => !string.IsNullOrEmpty(record.FullName)));
        Assert.Equal("81af58acebeca663", Digest(records.GroupBy(record => record.RecordType)
            .OrderBy(type => type.Key, StringComparer.Ordinal).Select(type => $"{type.Key} {type.Count()}")));
        Assert.Equal("4c8943c30ad65d97", Digest(records.OrderBy(record => record.FormId).Select(record =>
            $"{record.FormId:X8} {record.RecordType} {record.EditorId} {record.FullName}")));
    }

    /// <summary>
    ///     The topics with their flags, category, subtype and quest. 36,895 of the 40,860 are a scene's.
    /// </summary>
    [Fact]
    public async Task Topics_AreTheMasters()
    {
        var topics = (await LoadAsync()).DialogTopics;

        Assert.Equal(40_860, topics.Count);
        Assert.Equal(
            [
                ("Player", 819), ("Command", 11), ("Scene", 36_895), ("Combat", 878), ("Detection", 439),
                ("Miscellaneous", 1_737), ("Unknown 7", 81)
            ],
            topics.GroupBy(topic => topic.TopicType).OrderBy(type => type.Key)
                .Select(type => (type.First().TopicTypeName, type.Count())));
        Assert.Equal("01dd39d042ac29aa", Digest(topics.OrderBy(topic => topic.FormId).Select(topic =>
            $"{topic.FormId:X8} {topic.TopicFlags} {topic.TopicType} {topic.Subtype4CC} {topic.QuestFormId ?? 0:X8}")));
    }

    /// <summary>
    ///     The INFOs and their lines: 11,226 prompts of the player, 5,335 that store a shared INFO, and 20,409 that
    ///     name a speaker, in a condition on the subject or in ANAM, 11,275 of them by voice type alone.
    /// </summary>
    [Fact]
    public async Task Infos_AreTheMasters()
    {
        var infos = (await LoadAsync()).Dialogues;

        Assert.Equal(66_386, infos.Count);
        Assert.Equal(11_226, infos.Count(info => !string.IsNullOrEmpty(info.PromptText)));
        Assert.Equal(5_335, infos.Count(info => info.SharedInfoFormId is > 0));
        Assert.Equal(20_409, infos.Count(info => info.SpeakerFormId is > 0));
        Assert.Equal(11_275, infos.Count(info => info.SpeakerIsVoiceType));
        Assert.Equal("211789522291d7ed", Digest(infos.OrderBy(info => info.FormId).Select(info =>
            $"{info.FormId:X8} {info.TopicFormId ?? 0:X8} {info.SpeakerFormId ?? 0:X8} " +
            $"{info.SpeakerFactionFormId ?? 0:X8} {info.SpeakerRaceFormId ?? 0:X8} " +
            $"{info.SpeakerVoiceTypeFormId ?? 0:X8} {info.SharedInfoFormId ?? 0:X8} {info.PromptText}")));
        Assert.Equal("2cfe0386c2e5b6c3", Digest(infos.OrderBy(info => info.FormId).SelectMany(info =>
            info.Responses.Select(line => $"{info.FormId:X8} {line.ResponseNumber} {line.Text}"))));
    }

    /// <summary>
    ///     The scenes with their phases, actions and choices, and the scene each INFO starts. Near miss: Fallout 4's
    ///     four slots, which no Fallout 76 action stores.
    /// </summary>
    [Fact]
    public async Task Scenes_AreTheMasters()
    {
        var records = await LoadAsync();
        var scenes = records.Scenes;
        var actions = scenes.SelectMany(scene => scene.Actions).ToList();

        Assert.Equal((4_812, 15_947, 18_254),
            (scenes.Count, scenes.Sum(scene => scene.Phases.Count), actions.Count));
        Assert.Equal(1_324, scenes.SelectMany(scene => scene.Phases)
            .Sum(phase => phase.StartConditions.Count + phase.CompletionConditions.Count));
        Assert.Equal(
            [
                (SceneActionType.Dialogue, 11_056), (SceneActionType.Package, 2_047), (SceneActionType.Timer, 492),
                (SceneActionType.PlayerDialogue, 3_453), (SceneActionType.StartScene, 311),
                (SceneActionType.Radio, 895)
            ],
            actions.GroupBy(action => action.Type).OrderBy(type => type.Key).Select(type => (type.Key, type.Count())));
        Assert.Equal(15_288, actions.Count(action => action.AliasName is not null));
        Assert.Equal((12_541, 17), (actions.Sum(action => action.Fallout76Choices.Count),
            actions.Max(action => action.Fallout76Choices.Count)));
        Assert.DoesNotContain(actions, action => action.PlayerTopicFormIds.Exists(topic => topic != 0));
        Assert.Equal("86b105bb00d69628", Digest(scenes.OrderBy(scene => scene.FormId).SelectMany(scene =>
            scene.Actions.Select(action => ActionLine(scene, action)))));
        Assert.Equal("3cd9ed21d16275f5", Digest(records.Dialogues.OrderBy(info => info.FormId).Select(info =>
            $"{info.FormId:X8} {info.Fallout76!.Flags:X} {info.Fallout76.RecordFlags:X} " +
            $"{info.Fallout76.GroupFormId ?? 0:X8} {info.Fallout76.StartSceneFormId ?? 0:X8} " +
            $"{info.Fallout76.StartScenePhaseName} {info.Fallout76.StartScenePhase?.ToString(Invariant) ?? "-"}")));
    }

    /// <summary>One conversation as <c>dialogue scene</c> prints it; its words and links were read outside.</summary>
    [Fact]
    public async Task AScene_PrintsItsChoicesAndWhereTheyLead()
    {
        var lines = DialogueSceneCommand.Lines(await LoadAsync(), "00553C7D", out var found);

        Assert.True(found);
        Assert.Equal(
            [
                "SCEN 00553C7D Test_SetStageOnPhaseEnd_PlayerDialogue  quest 00018E1A DebugCorrieQuest  FNAM 0x1024",
                "Phase 0",
                "  Dialogue, TestSceneActor: This is private property and you're trespassing.",
                "Phase 1  Player Choice 01",
                "  Player Dialogue, TestSceneActor",
                "    Choice 1  \"I'm just here to check something out real quick.\"",
                "      All right. If it's real quick, I suppose I can spare a minute.",
                "        starts 00556021 Test_SceneCrash",
                "        flag 0x40 is set (End Running Scene in Fallout 4; not read in Fallout 76)",
                "    Choice 2  \"You're the one trespassing. I own this place.\"",
                "      If you owned it, then you'd know I'm supposed to be here.",
                "        starts this scene again at phase 1, \"Player Choice 01\"",
                "    Choice 3  \"No English?\"",
                "      You really expect me to believe that?",
                "Phase 2",
                "  Dialogue, TestSceneActor: (no text)"
            ], lines);
    }

    private static CultureInfo Invariant => CultureInfo.InvariantCulture;

    private static string ActionLine(SceneRecord scene, SceneAction action)
    {
        var choices = string.Join(' ', action.Fallout76Choices.Select(choice =>
            $"{choice.ExitTopicFormId ?? 0:X8}/{choice.ChoiceTopicFormId ?? 0:X8}"));
        return $"{scene.FormId:X8} {action.Index} {action.StoredType} {action.AliasId} " +
               $"{action.StartPhase?.ToString(Invariant) ?? "-"} {action.EndPhase?.ToString(Invariant) ?? "-"} " +
               $"{action.TopicFormId ?? 0:X8} {choices}";
    }

    private static async Task<RecordCollection> LoadAsync()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var master = RealAssetPaths.Masters.SeventySix();
        Assert.SkipWhen(master is null, "SeventySix.esm not found (set BETHESDA_TEST_DATA_ROOT or install the game).");
        Assert.SkipUnless(new FileInfo(master).Length == MeasuredLength,
            "SeventySix.esm is another version than the one measured.");
        return (await RealAssetEsmCache.LoadAsync(master, TestContext.Current.CancellationToken)).Records;
    }

    private static string Digest(IEnumerable<string> lines)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        foreach (var line in lines)
        {
            hash.AppendData(Encoding.UTF8.GetBytes(line + "\n"));
        }

        return Convert.ToHexStringLower(hash.GetHashAndReset())[..16];
    }
}
