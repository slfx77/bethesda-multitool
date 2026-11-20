using System.Buffers.Binary;
using System.IO.MemoryMappedFiles;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Quest;
using BethesdaMultitool.Core.Formats.Esm.Parsing;
using BethesdaMultitool.Core.Formats.Esm.Plugin.Writers.Encoders.Quest;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Semantic;
using Xunit;
using static BethesdaMultitool.Tests.Helpers.EsmTestRecordBuilder;

namespace BethesdaMultitool.Tests.Core.Formats.Esm;

/// <summary>
///     NV-ORDER: the DIAL fields New Vegas's walk order reads (rules 1 and 3): every QSTI in stored order
///     (<see cref="DialogTopicRecord.QuestOrder" />) and each INFC with the QSTI before it and its INFX
///     (<see cref="DialogTopicRecord.InfoLinks" />), read by the real plugin parser from synthetic DIAL bytes in both
///     byte orders. Today the parser keeps only the last QSTI and reads neither INFC nor INFX
///     (DialogueRecordHandler.cs:103-105 at cc6521bf1). Also: a load order's rebase maps the new FormIDs, and the
///     `dmp to-esm` DIAL encoder writes exactly what it wrote before.
/// </summary>
public sealed class DialogTopicWalkFieldsTests
{
    private const uint DialFormId = 0x00100000;
    private const uint QuestA = 0x00200001;
    private const uint QuestB = 0x00200002;
    private const uint InfoX = 0x00300001;
    private const uint InfoY = 0x00300002;
    private const uint InfoZ = 0x00300003;
    private const uint InfoW = 0x00300004;
    private const uint InfoV = 0x00300005;

    private static readonly string[] DialEncoderSignatures = ["EDID", "QSTI", "PNAM", "DATA"];
    private static readonly uint[] QuestsAB = [QuestA, QuestB];
    private static readonly uint[] RebasedQuestsAB = [QuestA | 0x01000000, QuestB | 0x01000000];

    /// <summary>
    ///     INFC v, INFX 5, then QSTI A, INFC x, INFX 1, QSTI B, INFC y, INFC z, INFX 2, QSTI A, INFC w: QuestOrder
    ///     [A, B] (A once), the links (none, v, 5), (A, x, 1), (B, y, none), (B, z, 2), (A, w, none), and QuestFormId
    ///     still the LAST QSTI. Near misses: today's empty lists; an INFX read in the other byte order (2 read as
    ///     0x02000000); A listed twice; the INFC before any QSTI given a quest or lost (fix list N4).
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void The_DIAL_parser_keeps_every_QSTI_and_each_INFC_with_its_INFX(bool bigEndian)
    {
        var topic = Assert.Single(ParseDial(DialBytes(bigEndian), bigEndian));

        Assert.Equal(QuestsAB, topic.QuestOrder);
        Assert.Equal(QuestA, topic.QuestFormId);
        Assert.Equal(5, topic.InfoLinks.Count);
        Assert.Equal(new DialogueInfoLink { QuestFormId = null, InfoFormId = InfoV, Index = 5 },
            topic.InfoLinks[0]);
        Assert.Equal(new DialogueInfoLink { QuestFormId = QuestA, InfoFormId = InfoX, Index = 1 },
            topic.InfoLinks[1]);
        Assert.Equal(new DialogueInfoLink { QuestFormId = QuestB, InfoFormId = InfoY, Index = null },
            topic.InfoLinks[2]);
        Assert.Equal(new DialogueInfoLink { QuestFormId = QuestB, InfoFormId = InfoZ, Index = 2 },
            topic.InfoLinks[3]);
        Assert.Equal(new DialogueInfoLink { QuestFormId = QuestA, InfoFormId = InfoW, Index = null },
            topic.InfoLinks[4]);
    }

    /// <summary>
    ///     A load order's rebase maps QuestOrder and each link's quest and INFO (EsmFormIdPropertyRegistry); the INFX
    ///     index stays. Near miss: the new properties not registered, so their FormIDs stay unmapped.
    /// </summary>
    [Fact]
    public void A_rebase_maps_the_QSTI_order_and_the_links()
    {
        var topic = new DialogTopicRecord
        {
            FormId = DialFormId,
            QuestOrder = [QuestA, QuestB],
            InfoLinks = [new DialogueInfoLink { QuestFormId = QuestA, InfoFormId = InfoX, Index = 3 }]
        };

        var rebased = RecordCollectionFormIdRebaser.RebaseModel(topic, id => id | 0x01000000,
            BethesdaGame.FalloutNewVegas);

        Assert.Equal(RebasedQuestsAB, rebased.QuestOrder);
        var link = Assert.Single(rebased.InfoLinks);
        Assert.Equal(QuestA | 0x01000000, link.QuestFormId);
        Assert.Equal(InfoX | 0x01000000, link.InfoFormId);
        Assert.Equal(3, link.Index);
    }

    /// <summary>
    ///     `dmp to-esm`'s DIAL writer (DialEncoder.EncodeNew) must not change: a topic carrying the new fields still
    ///     writes EDID, one QSTI (QuestFormId), PNAM and DATA, and no INFC or INFX. Near miss: the new fields
    ///     written. (ScriptDialogueEncoderTests.DialEncoder_EncodeNew_AllOptionals_CanonicalOrderNoTnam pins the rest.)
    /// </summary>
    [Fact]
    public void The_dmp_to_esm_DIAL_encoder_ignores_the_new_fields()
    {
        var topic = new DialogTopicRecord
        {
            FormId = DialFormId,
            EditorId = "SyntheticTopic",
            QuestFormId = QuestB,
            QuestOrder = [QuestA, QuestB],
            InfoLinks = [new DialogueInfoLink { QuestFormId = QuestA, InfoFormId = InfoX, Index = 0 }]
        };

        var encoded = DialEncoder.EncodeNew(topic);

        Assert.Equal(DialEncoderSignatures, encoded.Subrecords.Select(subrecord => subrecord.Signature));
        // The QSTI written is QuestFormId (B), never QuestOrder[0] (A).
        Assert.Equal(QuestB, BinaryPrimitives.ReadUInt32LittleEndian(
            Assert.Single(encoded.Subrecords, subrecord => subrecord.Signature == "QSTI").Bytes));
    }

    private static byte[] DialBytes(bool bigEndian)
    {
        byte[] U32(uint value)
        {
            var bytes = new byte[4];
            if (bigEndian)
            {
                BinaryPrimitives.WriteUInt32BigEndian(bytes, value);
            }
            else
            {
                BinaryPrimitives.WriteUInt32LittleEndian(bytes, value);
            }

            return bytes;
        }

        byte[] I32(int value) => U32(unchecked((uint)value));

        return BuildRecordBytes(DialFormId, "DIAL", bigEndian,
            ("EDID", NullTermString("SyntheticTopic")),
            ("INFC", U32(InfoV)),
            ("INFX", I32(5)),
            ("QSTI", U32(QuestA)),
            ("INFC", U32(InfoX)),
            ("INFX", I32(1)),
            ("QSTI", U32(QuestB)),
            ("INFC", U32(InfoY)),
            ("INFC", U32(InfoZ)),
            ("INFX", I32(2)),
            ("QSTI", U32(QuestA)),
            ("INFC", U32(InfoW)),
            ("PNAM", U32(0x42480000)),
            ("DATA", new byte[] { 0x00, 0x00 }));
    }

    /// <summary>Runs the plugin parser's DIAL loop over one DIAL's bytes (as StoredInfoFlagsTests runs INFO).</summary>
    private static List<DialogTopicRecord> ParseDial(byte[] recordBytes, bool bigEndian)
    {
        var mainRecord = MakeRecord("DIAL", DialFormId, 0, (uint)(recordBytes.Length - 24), bigEndian);
        var scanResult = MakeScanResult([mainRecord]);

        using var mmf = MemoryMappedFile.CreateNew(null, recordBytes.Length);
        using var accessor = mmf.CreateViewAccessor(0, recordBytes.Length);
        accessor.WriteArray(0, recordBytes, 0, recordBytes.Length);

        var parser = new RecordParser(scanResult, new Dictionary<uint, string>(), accessor, recordBytes.Length);
        return parser.ParseDialogTopics();
    }
}
