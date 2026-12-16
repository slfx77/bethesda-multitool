using System.Globalization;
using BethesdaMultitool.Core.EsmView.Dialogue;
using BethesdaMultitool.Core.Formats.Esm.Models.Dialogue;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Quest;
using BethesdaMultitool.Core.Formats.Esm.Parsing;
using BethesdaMultitool.Core.Formats.Esm.Parsing.Dialogue;
using BethesdaMultitool.Core.Formats.Esm.RecordModel.Decoding;
using BethesdaMultitool.Core.Formats.Esm.Records;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Localization;
using Slfx77.Multitool.Core.Localization;
using Xunit;
using static BethesdaMultitool.Tests.Core.Formats.Esm.Parsing.Fallout4ScenePluginBytes;

namespace BethesdaMultitool.Tests.Core.EsmView.Dialogue;

/// <summary>
///     F4-SCENE-READ tests 13 and 14: the two window changes the package states (design fix S6). The extractor's new
///     Fallout 4 reads are the reader's truth, so they reach the existing Fallout 4 topic view without any window code
///     changing. Each is pinned here on Fallout 4 and on Fallout 76, which stores the same subrecords; the near miss of
///     each is the view without the read.
/// </summary>
public sealed class Fallout4SceneWindowChangeTests
{
    /// <summary>
    ///     Test 13, window change 1. A Fallout 4 INFO with DNAM and no NAM1 now reads the shared note
    ///     (Dialogue_TextShared) instead of the missing-text note, and its row carries the DNAM INFO, the value
    ///     DialogueConversationBuilder.MoreLeadRows turns into the "Lines stored in" lead row of Details (App code, not
    ///     run by this suite). Near miss: the missing-text note, as for an INFO that stores neither.
    /// </summary>
    [Theory]
    [InlineData(BethesdaGame.Fallout4)]
    [InlineData(BethesdaGame.Fallout76)]
    public void SharedInfo_ReadsTheSharedNote(BethesdaGame game)
    {
        var strings = English();

        var shared = ResponseRowPlan.Row(Build(game, [U32("DNAM", 0x00017AB5)]), 1, Name, ResponseWhen.None,
            true, strings);
        var neither = ResponseRowPlan.Row(Build(game, []), 1, Name, ResponseWhen.None, true, strings);

        Assert.Equal(strings.GetString("Dialogue_TextShared"), shared.TextNote);
        Assert.Equal(0x00017AB5u, shared.SharedInfoFormId);
        Assert.Equal(strings.GetString("Dialogue_TextMissing"), neither.TextNote);
        Assert.Null(neither.SharedInfoFormId);
        Assert.NotEqual(shared.TextNote, neither.TextNote);
    }

    /// <summary>
    ///     Test 14, window change 2. A Fallout 4 GREE topic whose first INFO has RNAM "Hello there" gives the
    ///     SpeakerGreeting step the prompt "Hello there" (DialogueStep.cs SpeakerGreeting takes the first INFO's
    ///     PromptText). Near miss: the topic's display text, here the response "Hello yourself.", as without RNAM.
    /// </summary>
    [Theory]
    [InlineData(BethesdaGame.Fallout4)]
    [InlineData(BethesdaGame.Fallout76)]
    public void Prompt_BecomesTheGreetingStepsPrompt(BethesdaGame game)
    {
        var prompted = Step(Build(game, [Z("RNAM", "Hello there"), Z("NAM1", "Hello yourself.")]));
        var silent = Step(Build(game, [Z("NAM1", "Hello yourself.")]));

        Assert.Equal("Hello there", prompted.Prompt);
        Assert.Equal(0x100u, prompted.PromptSourceInfoFormId);
        Assert.Equal("Hello yourself.", silent.Prompt);
    }

    /// <summary>
    ///     Window change 3 (fix list item 4). A Fallout 4 INFO that stores BOTH NAM1 text and DNAM (845 in the master:
    ///     6,958 with DNAM less 6,113 without NAM1; 00056895 and the four phase 2 player INFOs of Codsworth's scene)
    ///     keeps its own words and no note, and its row now carries the DNAM INFO, so MoreLeadRows adds "Lines stored
    ///     in 0x..." to the Details of a row that shows its own lines (App code: the test pins the row field it reads).
    ///     Whether that row should show is F4-2's to decide. Near miss: no SharedInfoFormId.
    /// </summary>
    [Theory]
    [InlineData(BethesdaGame.Fallout4)]
    [InlineData(BethesdaGame.Fallout76)]
    public void OwnWordsWithDnam_CarryTheSharedInfoToDetails(BethesdaGame game)
    {
        IReadOnlyList<RawSubrecord> subrecords = [Z("NAM1", "Well of course I'm still here."), U32("DNAM", 0x000A51AD)];

        var row = ResponseRowPlan.Row(Build(game, subrecords), 1, Name, ResponseWhen.None, true, English());

        Assert.Equal("Well of course I'm still here.", row.LineText);
        Assert.Null(row.TextNote);
        Assert.Equal(0x000A51ADu, row.SharedInfoFormId);
    }

    /// <summary>
    ///     Fix list item 8: a subtitle the transcriber CSV holds for a Fallout 4 INFO with DNAM and no NAM1 is shown as
    ///     before F4-SCENE-READ (the subtitles first); the shared note applies only where the CSV holds none (test 13).
    ///     A Skyrim-shaped INFO (no Fallout 4 data) keeps the shared note first, as today. Near miss: the shared note
    ///     displacing the subtitle.
    /// </summary>
    [Fact]
    public void Fallout4Subtitle_IsNotDisplacedByTheSharedNote()
    {
        var strings = English();
        IReadOnlyList<RawSubrecord> subrecords = [U32("DNAM", 0x00017AB5)];
        var fallout4 = Build(BethesdaGame.Fallout4, subrecords);
        var skyrimShaped = fallout4 with { Fallout4 = null };

        var row = ResponseRowPlan.Row(fallout4, 1, Name, ResponseWhen.None, true, strings, Subtitle);
        var skyrimRow = ResponseRowPlan.Row(skyrimShaped, 1, Name, ResponseWhen.None, true, strings, Subtitle);

        Assert.Equal(strings.GetString("Dialogue_TextFromSubtitles"), row.TextNote);
        Assert.Equal("As I live and breathe!", Assert.Single(row.Parts).Text);
        Assert.Equal(strings.GetString("Dialogue_TextShared"), skyrimRow.TextNote);
        Assert.Empty(skyrimRow.Parts);
    }

    private static string? Subtitle(uint formId) => formId == 0x100 ? "As I live and breathe!" : null;

    private static DialogueStep Step(DialogueRecord info)
    {
        var greeting = new TopicDialogueNode
        {
            Topic = new DialogTopicRecord { FormId = 0x200, Subtype4CC = "GREE" },
            TopicFormId = 0x200,
            InfoChain = [new InfoDialogueNode { Info = info }]
        };
        return DialogueStepRules.SpeakerGreeting(greeting, 0x5000, greeting.InfoChain);
    }

    private static DialogueRecord Build(BethesdaGame game, IReadOnlyList<RawSubrecord> subrecords)
    {
        var context = new RecordParserContext(new EsmRecordScanResult { Game = game });
        return Fallout4DialogueExtractor.Instance.BuildInfo(0x100, null, 0x200, 0, subrecords, false, context);
    }

    private static string Name(uint? formId) => formId is { } id ? $"0x{id:X8}" : "nobody";

    private static IStringCatalog English() => ApplicationStrings.Create(CultureInfo.GetCultureInfo("en-US"));
}
