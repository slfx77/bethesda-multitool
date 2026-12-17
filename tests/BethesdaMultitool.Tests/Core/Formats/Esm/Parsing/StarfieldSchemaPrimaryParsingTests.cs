using System.Buffers.Binary;
using System.IO.MemoryMappedFiles;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Parsing;
using BethesdaMultitool.Core.Formats.Esm.RecordModel;
using BethesdaMultitool.Core.Formats.Esm.Records;
using BethesdaMultitool.Core.Games;
using Xunit;
using static BethesdaMultitool.Tests.Helpers.EsmTestRecordBuilder;

namespace BethesdaMultitool.Tests.Core.Formats.Esm.Parsing;

/// <summary>Checks the Starfield schema route and its typed world-data bridge through the public parser.</summary>
public sealed class StarfieldSchemaPrimaryParsingTests
{
    private const uint GmstFormId = 0x100;
    private const uint QuestFormId = 0x200;
    private const uint TopicFormId = 0x300;
    private const uint InfoFormId = 0x400;
    private const uint StarFormId = 0x500;

    [Fact]
    public void ParseAll_DecodesGatedTypesAndDialogue_AndBridgesTypedSettings()
    {
        WithParsed(Fixtures(), (parsed, schemaOnly) =>
        {
            var gmst = Assert.Single(parsed.GenericRecords, r => r.RecordType == "GMST");
            Assert.NotNull(gmst.DecodedTree);
            Assert.Equal("2.5", Assert.Single(gmst.DecodedTree!, n => n.Signature == "DATA").Value);
            Assert.Equal("fTestSetting", Assert.Single(parsed.GameSettings).EditorId);

            var topic = Assert.Single(parsed.GenericRecords, r => r.RecordType == "DIAL");
            var infos = Assert.Single(topic.DecodedTree!, n => n.Signature == "TIFL");
            Assert.Equal("2 item(s)", infos.Value);
            Assert.Equal([0x401u, InfoFormId], infos.Children.Select(c => c.FormId!.Value));

            Assert.Equal(QuestFormId, Assert.Single(parsed.Quests).FormId);
            Assert.Equal(TopicFormId, Assert.Single(parsed.DialogTopics).FormId);
            var questNode = Assert.Single(parsed.DialogueTree!.QuestTrees).Value;
            Assert.Equal("Test quest", questNode.QuestName);
            var sorted = Assert.Single(questNode.Topics).InfoChain.Select(node => node.Info.FormId);
            Assert.Equal([0x401u, InfoFormId], sorted);
            var quest = Assert.Single(parsed.Quests);
            Assert.Equal((byte)73, quest.Priority);
            Assert.Equal(65530, Assert.Single(quest.Stages).Index);
            Assert.Collection(quest.StageEntries,
                first => Assert.Equal("Log entry", first.LogText),
                last => Assert.Null(last.LogText));
            Assert.Null(quest.Stages[0].LogEntry);
            Assert.Equal("Objective", Assert.Single(quest.Objectives).DisplayText);
            Assert.Single(quest.Conditions);
            Assert.Empty(quest.Objectives[0].Targets); // QSTA carries an alias index, not a FormID.

            // Near miss on the same parse: the ungated STDT lists with no tree while the typed StarData stays. INFO,
            // gated since SF-VMAD-WALK, decodes too, and typed dialogue is available in both results.
            Assert.Null(Assert.Single(parsed.GenericRecords, r => r.RecordType == "STDT").DecodedTree);
            Assert.Equal(2, parsed.GenericRecords.Count(r => r.RecordType == "INFO" && r.DecodedTree is not null));
            Assert.Equal(StarFormId, Assert.Single(parsed.StarData).FormId);
            Assert.Equal(QuestFormId, Assert.Single(schemaOnly.Quests).FormId);
            Assert.Equal(TopicFormId, Assert.Single(schemaOnly.DialogTopics).FormId);
            Assert.Equal(6, schemaOnly.GenericRecords.Count);
        });
    }

    private static Fixture[] Fixtures()
    {
        return
        [
            new Fixture("GMST", GmstFormId, BuildRecordBytes(GmstFormId, "GMST", false,
                ("EDID", NullTermString("fTestSetting")), ("DATA", F32(2.5f)))),
            new Fixture("QUST", QuestFormId, BuildRecordBytes(QuestFormId, "QUST", false,
                ("EDID", NullTermString("TestQuest")), ("FULL", NullTermString("Test quest")),
                ("DNAM", [1, 0, 0, 0, 73, 0, 0, 0, 0, 0, 0, 0]), ("CTDA", new byte[32]),
                ("NEXT", []), ("CTDA", new byte[32]), ("INDX", [250, 255, 0, 0]), ("QSDT", [1]),
                ("CNAM", NullTermString("Log entry")), ("QSDT", [2]), ("QOBJ", [10, 0]), ("NNAM", NullTermString("Objective")),
                ("QSTA", new byte[12]), ("CTDA", new byte[32]), ("ANAM", U32(1)), ("ALST", U32(0)),
                ("CTDA", new byte[32]))),
            new Fixture("DIAL", TopicFormId, BuildRecordBytes(TopicFormId, "DIAL", false,
                ("EDID", NullTermString("TestTopic")), ("QNAM", U32(QuestFormId)),
                ("TIFL", [.. U32(0x401), .. U32(InfoFormId)]))),
            new Fixture("INFO", InfoFormId, BuildRecordBytes(InfoFormId, "INFO", false,
                ("PNAM", U32(0)))),
            new Fixture("INFO", 0x401, BuildRecordBytes(0x401, "INFO", false, ("ENAM", U32(0)))),
            new Fixture("STDT", StarFormId, BuildRecordBytes(StarFormId, "STDT", false,
                ("EDID", NullTermString("TestStar")), ("DNAM", U32(0)), ("SNAM", U32(0)), ("PNAM", U32(0))))
        ];
    }

    /// <summary>
    ///     A copy of <c>StarfieldStdtSunpProductionParsingTests.ParseRecords</c> (private there) that keeps the mapped
    ///     view alive while the assertions read the lazily decoded trees, and also runs the schema parser alone.
    /// </summary>
    private static void WithParsed(Fixture[] fixtures, Action<RecordCollection, RecordCollection> assert)
    {
        var allBytes = new byte[fixtures.Sum(fixture => fixture.Bytes.Length)];
        var descriptors = new List<DetectedMainRecord>(fixtures.Length);
        var offset = 0;
        foreach (var fixture in fixtures)
        {
            fixture.Bytes.CopyTo(allBytes, offset);
            descriptors.Add(new DetectedMainRecord(
                fixture.RecordType, checked((uint)(fixture.Bytes.Length - 24)), 0, fixture.FormId, offset, false)
            {
                FormVersion = 581
            });
            offset += fixture.Bytes.Length;
        }

        using var mmf = MemoryMappedFile.CreateNew(null, allBytes.Length);
        using var accessor = mmf.CreateViewAccessor(0, allBytes.Length);
        accessor.WriteArray(0, allBytes, 0, allBytes.Length);
        var parsed = new RecordParser(Scan(descriptors), accessor: accessor, fileSize: allBytes.Length).ParseAll();
        var schemaOnly = new SchemaDrivenRecordParser(
                new RecordParserContext(Scan(descriptors), accessor: accessor, fileSize: allBytes.Length),
                EsmSchemas.ForGame(BethesdaGame.Starfield)!)
            .ParseAll();
        assert(parsed, schemaOnly);
    }

    private static EsmRecordScanResult Scan(List<DetectedMainRecord> descriptors)
    {
        return new EsmRecordScanResult
        {
            Game = BethesdaGame.Starfield,
            MainRecords = descriptors,
            TopicToInfoMap = new Dictionary<uint, List<uint>> { [TopicFormId] = [InfoFormId, 0x401] }
        };
    }

    private static byte[] U32(uint value)
    {
        var bytes = new byte[4];
        BinaryPrimitives.WriteUInt32LittleEndian(bytes, value);
        return bytes;
    }

    private static byte[] F32(float value)
    {
        var bytes = new byte[4];
        BinaryPrimitives.WriteSingleLittleEndian(bytes, value);
        return bytes;
    }

    private sealed record Fixture(string RecordType, uint FormId, byte[] Bytes);
}
