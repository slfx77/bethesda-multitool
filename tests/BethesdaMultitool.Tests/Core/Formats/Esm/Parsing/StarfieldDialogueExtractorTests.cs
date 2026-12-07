using System.Buffers.Binary;
using BethesdaMultitool.Core.Formats.Esm.Localization;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Dialogue;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Quest;
using BethesdaMultitool.Core.Formats.Esm.Parsing;
using BethesdaMultitool.Core.Formats.Esm.Parsing.Dialogue;
using BethesdaMultitool.Core.Formats.Esm.RecordModel.Decoding;
using BethesdaMultitool.Core.Formats.Esm.Records;
using BethesdaMultitool.Core.Games;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Esm.Parsing;

public sealed class StarfieldDialogueExtractorTests
{
    private const uint Actor = 0x101;
    private const uint OtherActor = 0x102;

    [Fact]
    public void Topic_KeepsNativeCategoryFlagsQuestAndTopicInfoList()
    {
        var topic = StarfieldDialogueExtractor.Instance.BuildTopic(1, "Topic01",
        [
            new("FULL", Word(3)), new("DATA", [1, 2, 17, 0]), new("SNAM", "SCEN"u8.ToArray()),
            new("QNAM", Word(0x100)), new("ANAM", Word(Actor)), new("PNAM", Word(0x42480000)),
            new("TIFL", [.. Word(18), .. Word(11)])
        ], false, Context());

        Assert.Equal("Prompt", topic.FullName);
        Assert.Equal((byte)2, topic.TopicType);
        Assert.Equal("Scene", topic.TopicTypeName);
        Assert.Equal((byte)1, topic.TopicFlags);
        Assert.False(topic.IsRumors);
        Assert.False(topic.IsTopLevel);
        Assert.Equal((ushort)17, topic.StarfieldSubtype);
        Assert.Equal("SCEN", topic.Subtype4CC);
        Assert.Equal(0x100u, topic.QuestFormId);
        Assert.Null(topic.SpeakerFormId); // DIAL ANAM is an affinity event.
        Assert.Equal(50f, topic.Priority);
        Assert.Equal(new uint[] { 18, 11 }, topic.StarfieldInfoOrder);
        Assert.Equal(2, topic.ResponseCount);
    }

    [Fact]
    public void Info_ReadsSeparateWwiseMetadataAndTheOwningEnglishTableForEachText()
    {
        RawSubrecord[] subs =
        [
            new("TRDA", [.. Word(0x99), .. Word(0x44332211), .. Word(0x3F000000)]),
            new("TROT", new byte[8]), new("NAM1", Word(3)), new("TRDA", new byte[11]), new("NAM1", Word(0)),
            new("RNAM", Word(3)), new("ANAM", Word(Actor)), new("DNAM", Word(0x13)),
            new("GNAM", Word(0x14)), new("ENAM", [0x26, 0x08, 0x34, 0x12]), new("PNAM", [])
        ];
        var info = StarfieldDialogueExtractor.BuildInfo(1, null, 2, 4, subs, false, Context(), 0x40);

        Assert.Equal(2u, info.TopicFormId);
        Assert.Equal("Prompt", info.PromptText);
        Assert.Equal(Actor, info.SpeakerFormId);
        Assert.Equal(0x13u, info.SharedInfoFormId);
        Assert.Null(info.PreviousInfo); // The zero-length INFO PNAM is a head-tracking marker.
        Assert.True(info.IsRandom);
        Assert.True(info.IsRandomEnd);
        Assert.False(info.IsSayOnce); // Bit 2 has a different meaning for an INFO group.
        Assert.Equal(new StarfieldInfoData(0x826, 0x1234, 0x40, 0x14), info.Starfield);
        Assert.Collection(info.Responses,
            first =>
            {
                Assert.Equal("Response", first.Text);
                Assert.Equal(new StarfieldResponseData(0x99, 0x44332211, 0.5f), first.Starfield);
                Assert.Equal((byte)0, first.ResponseNumber);
                Assert.Null(first.SoundFormId);
            },
            second =>
            {
                Assert.Equal(string.Empty, second.Text);
                Assert.Null(second.Starfield);
            });
    }

    [Fact]
    public void SubjectRestriction_DoesNotAssignAnOrOperandTargetAliasNegationOrForeignType()
    {
        var context = Context();
        var extractor = StarfieldDialogueExtractor.Instance;
        Assert.Equal(Actor, Read(Condition(Actor)).SpeakerFormId);
        Assert.Null(Read(Condition(Actor, 1), Condition(OtherActor)).SpeakerFormId);
        Assert.Null(Read(Condition(Actor), Condition(OtherActor)).SpeakerFormId);
        Assert.Null(Read(Condition(Actor, runOn: 1)).SpeakerFormId);
        Assert.Null(Read(Condition(Actor, runOn: 5)).SpeakerFormId);
        Assert.Null(Read(Condition(Actor, flag: 2)).SpeakerFormId);
        Assert.Null(Read(Condition(Actor, value: 0)).SpeakerFormId);
        Assert.Null(Read(Condition(Actor, flag: 4)).SpeakerFormId);
        Assert.Null(Read(Condition(0x200)).SpeakerFormId);
        var explicitSpeaker = Read(Condition(Actor), new RawSubrecord("ANAM", Word(OtherActor)),
            new RawSubrecord("CTDA", new byte[28]));
        Assert.Equal(OtherActor, explicitSpeaker.SpeakerFormId);
        Assert.Single(explicitSpeaker.Conditions);
        var withString = Read(Condition(Actor), new RawSubrecord("CIS2", "State\0"u8.ToArray()),
            new RawSubrecord("GNAM", Word(4)), new RawSubrecord("CIS2", "Orphan\0"u8.ToArray()));
        Assert.Equal("State", Assert.Single(withString.Conditions).Parameter2String);

        DialogueRecord Read(params RawSubrecord[] subs) =>
            extractor.BuildInfo(1, null, null, 0, subs, false, context);
    }

    private static RawSubrecord Condition(uint actor, byte flag = 0, uint runOn = 0, float value = 1)
    {
        var data = new byte[32];
        data[0] = flag;
        BinaryPrimitives.WriteSingleLittleEndian(data.AsSpan(4), value);
        BinaryPrimitives.WriteUInt16LittleEndian(data.AsSpan(8), 72);
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(12), actor);
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(20), runOn);
        return new RawSubrecord("CTDA", data);
    }

    private static byte[] Word(uint value)
    {
        var data = new byte[4];
        BinaryPrimitives.WriteUInt32LittleEndian(data, value);
        return data;
    }

    private static RecordParserContext Context()
    {
        var scan = new EsmRecordScanResult
        {
            Game = BethesdaGame.Starfield,
            MainRecords =
            [
                new DetectedMainRecord("NPC_", 0, 0, Actor, 0, false),
                new DetectedMainRecord("NPC_", 0, 0, OtherActor, 24, false),
                new DetectedMainRecord("FLST", 0, 0, 0x200, 48, false)
            ]
        };
        var tables = LocalizedStringTables.Create(new Dictionary<uint, string> { [3] = "Prompt" },
            new Dictionary<uint, string> { [3] = "Description" },
            new Dictionary<uint, string> { [3] = "Response" }, false);
        return new RecordParserContext(scan, localizedStrings: tables);
    }
}
