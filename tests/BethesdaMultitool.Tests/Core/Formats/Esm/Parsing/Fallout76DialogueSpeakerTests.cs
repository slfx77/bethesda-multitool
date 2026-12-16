using BethesdaMultitool.Core.EsmView.Dialogue;
using BethesdaMultitool.Core.Formats.Esm.Export.Support;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Quest;
using BethesdaMultitool.Core.Formats.Esm.Parsing;
using BethesdaMultitool.Core.Formats.Esm.Parsing.Dialogue;
using BethesdaMultitool.Core.Formats.Esm.Presentation;
using BethesdaMultitool.Core.Formats.Esm.RecordModel.Decoding;
using BethesdaMultitool.Core.Formats.Esm.Records;
using BethesdaMultitool.Core.Formats.Esm.Script.Conditions;
using BethesdaMultitool.Core.Games;
using Xunit;
using static BethesdaMultitool.Tests.Core.Formats.Esm.Parsing.Fallout4ScenePluginBytes;
using Record = BethesdaMultitool.Tests.Core.Formats.Esm.Parsing.Fallout4ScenePluginBytes.Record;

namespace BethesdaMultitool.Tests.Core.Formats.Esm.Parsing;

/// <summary>
///     A Fallout 76 INFO's ANAM names a voice type more often than a person, and the line then says so. The voice type
///     stays the line's speaker too, so the lists by speaker keep it: many belong to one character.
/// </summary>
public sealed class Fallout76DialogueSpeakerTests
{
    private const uint Person = 0x01000100;
    private const uint Voice = 0x01000200;
    private const uint OtherVoice = 0x01000201;
    private const uint Topic = 0x01000300;
    private const uint ByPerson = 0x01000401;
    private const uint ByVoice = 0x01000402;
    private const uint ByCondition = 0x01000403;
    private const uint ByBoth = 0x01000404;
    private const ushort GetIsId = 72;
    private const ushort GetIsVoiceType = 426;

    /// <summary>
    ///     The type of the record that ANAM names decides. An ANAM's voice goes before a condition's, and a person a
    ///     condition names before an ANAM's voice. Control: the same bytes in Fallout 4, where every ANAM names a
    ///     person, keep what the condition says.
    /// </summary>
    [Fact]
    public void AnAnamThatNamesAVoiceType_IsAVoice()
    {
        var fallout76 = Sample(BethesdaGame.Fallout76);
        var fallout4 = Sample(BethesdaGame.Fallout4);

        AssertSpeaker(fallout76, ByPerson, Person, null, false);
        AssertSpeaker(fallout76, ByVoice, Voice, Voice, true);
        AssertSpeaker(fallout76, ByCondition, null, OtherVoice, false);
        AssertSpeaker(fallout76, ByBoth, Person, Voice, false);
        AssertSpeaker(fallout4, ByVoice, Voice, OtherVoice, false);
    }

    /// <summary>The views name such a speaker once, as a voice type. Control: a person has the Speaker row.</summary>
    [Fact]
    public void TheViews_NameAVoiceOnce()
    {
        var records = Sample(BethesdaGame.Fallout76);

        Assert.Equal(["Speaker Voice Type"], Rows(records, ByVoice));
        Assert.Equal(["Speaker"], Rows(records, ByPerson));
        Assert.Equal(["Speaker Voice Type"], Entries(records, ByVoice));
        Assert.Equal(["Speaker"], Entries(records, ByPerson));
    }

    /// <summary>
    ///     Only a condition that runs on the subject names the speaker: GetIsID on the target says whom the line is
    ///     said to, on a quest alias who another actor is (in Fallout 4 the wrong person for about 720 INFOs). Near
    ///     miss: the first GetIsID, whoever it runs on.
    /// </summary>
    /// <param name="game">The game.</param>
    /// <param name="runOn">The other condition's Run On: the target, the combat target or a quest alias.</param>
    [Theory]
    [InlineData(BethesdaGame.Skyrim, 1u)]
    [InlineData(BethesdaGame.Skyrim, 3u)]
    [InlineData(BethesdaGame.Fallout4, 1u)]
    [InlineData(BethesdaGame.Fallout4, 5u)]
    [InlineData(BethesdaGame.Fallout76, 5u)]
    public void AConditionOnSomebodyElse_NamesNoSpeaker(BethesdaGame game, uint runOn)
    {
        const uint somebodyElse = 0x01000101;
        var context = new RecordParserContext(new EsmRecordScanResult { Game = game });
        RawSubrecord other = Ctda(GetIsId, 1, somebodyElse, runOn: runOn), subject = Ctda(GetIsId, 1, Person);

        var both = DialogueExtractors.For(game).BuildInfo(1, null, Topic, 0, [other, subject], false, context);
        var one = DialogueExtractors.For(game).BuildInfo(1, null, Topic, 0, [other], false, context);

        Assert.Equal(Person, both.SpeakerFormId);
        Assert.Null(one.SpeakerFormId);
        Assert.Equal(2, both.Conditions.Count);
    }

    private static void AssertSpeaker(RecordCollection records, uint formId, uint? speaker, uint? voice, bool isVoice)
    {
        var info = Info(records, formId);
        Assert.Equal(speaker, info.SpeakerFormId);
        Assert.Equal(voice, info.SpeakerVoiceTypeFormId);
        Assert.Equal(isVoice, info.SpeakerIsVoiceType);
    }

    private static string[] Rows(RecordCollection records, uint formId)
    {
        return
        [
            .. DialogueRecordDetailBuilder.BuildRecordDetailRows(Info(records, formId), null, id => $"{id:X8}",
                    id => $"{id:X8}", game: records.Game)
                .Where(row => row.LinkFormId is Person or Voice or OtherVoice && row.Label.StartsWith("Speaker",
                    StringComparison.Ordinal))
                .Select(row => row.Label)
        ];
    }

    private static string[] Entries(RecordCollection records, uint formId)
    {
        var model = DialogueInfoDetailBuilder.Build(Info(records, formId), records, FormIdResolver.Empty,
            ConditionDisplayContext.From(records, FormIdResolver.Empty), false);
        return
        [
            .. model.Sections.SelectMany(section => section.Entries)
                .Where(entry => entry.Label.StartsWith("Speaker", StringComparison.Ordinal) && entry.Value is not null)
                .Select(entry => entry.Label)
        ];
    }

    private static DialogueRecord Info(RecordCollection records, uint formId)
    {
        return Assert.Single(records.Dialogues, info => info.FormId == formId);
    }

    private static RecordCollection Sample(BethesdaGame game)
    {
        return Parse(game,
        [
            new Record("NPC_", Person, 0, [Z("EDID", "Person")]),
            new Record("VTYP", Voice, 0, [Z("EDID", "Voice")]),
            new Record("VTYP", OtherVoice, 0, [Z("EDID", "OtherVoice")]),
            new Record("DIAL", Topic, 0, [Z("EDID", "Topic"), Sub("DATA", [0, 2, 0, 0])]),
            new Record("INFO", ByPerson, 0, [U32("ANAM", Person), Z("NAM1", "One.")]),
            new Record("INFO", ByVoice, 0,
                [Ctda(GetIsVoiceType, 1, OtherVoice), U32("ANAM", Voice), Z("NAM1", "Two.")]),
            new Record("INFO", ByCondition, 0, [Ctda(GetIsVoiceType, 1, OtherVoice), Z("NAM1", "Three.")]),
            new Record("INFO", ByBoth, 0, [Ctda(GetIsId, 1, Person), U32("ANAM", Voice), Z("NAM1", "Four.")])
        ], new Dictionary<uint, List<uint>> { [Topic] = [ByPerson, ByVoice, ByCondition, ByBoth] });
    }
}
