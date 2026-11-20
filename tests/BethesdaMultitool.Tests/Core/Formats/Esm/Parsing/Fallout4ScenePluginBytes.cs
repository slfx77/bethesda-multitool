using System.Buffers.Binary;
using System.Text;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Parsing;
using BethesdaMultitool.Core.Formats.Esm.RecordModel.Decoding;
using BethesdaMultitool.Core.Formats.Esm.Records;
using BethesdaMultitool.Core.Formats.Esm.Runtime;
using BethesdaMultitool.Core.Games;

namespace BethesdaMultitool.Tests.Core.Formats.Esm.Parsing;

/// <summary>
///     Synthetic little-endian Fallout 4 (or Fallout 76) records for the F4-SCENE-READ tests, made of nothing but the
///     subrecords xEdit's layout names, and their parse through the real <see cref="SchemaDrivenRecordParser" /> over a
///     byte buffer (no schema, as ModernDialogueExtractorEndiannessTests parses). No game data.
/// </summary>
internal static class Fallout4ScenePluginBytes
{
    /// <summary>DIAL DATA: topic flags 0x01 (topic DAB), category 2, subtype word 0 (a static field: CA1861).</summary>
    private static readonly byte[] SceneTopicData = [0x01, 2, 0, 0];

    /// <summary>One record to lay out: type, FormID, header form flags and subrecords.</summary>
    internal sealed record Record(string Type, uint FormId, uint Flags, IReadOnlyList<RawSubrecord> Subrecords);

    internal static RawSubrecord Sub(string signature, byte[] data) => new(signature, data);

    internal static RawSubrecord Empty(string signature) => new(signature, []);

    internal static RawSubrecord U16(string signature, ushort value)
    {
        var data = new byte[2];
        BinaryPrimitives.WriteUInt16LittleEndian(data, value);
        return new RawSubrecord(signature, data);
    }

    internal static RawSubrecord U32(string signature, uint value)
    {
        var data = new byte[4];
        BinaryPrimitives.WriteUInt32LittleEndian(data, value);
        return new RawSubrecord(signature, data);
    }

    internal static RawSubrecord I32(string signature, int value)
    {
        var data = new byte[4];
        BinaryPrimitives.WriteInt32LittleEndian(data, value);
        return new RawSubrecord(signature, data);
    }

    /// <summary>A zero-terminated Windows-1252 string (inline: the synthetic plugin is not localized).</summary>
    internal static RawSubrecord Z(string signature, string text) =>
        new(signature, [.. Encoding.ASCII.GetBytes(text), 0]);

    /// <summary>
    ///     A 32-byte CTDA: type byte (operator in bits 5..7, OR bit 0), comparison value, function index, parameters,
    ///     Run On and reference, Parameter #3 -1.
    /// </summary>
    internal static RawSubrecord Ctda(ushort function, float value, uint parameter1 = 0, byte type = 0,
        uint runOn = 0, uint reference = 0)
    {
        var data = new byte[32];
        data[0] = type;
        BinaryPrimitives.WriteSingleLittleEndian(data.AsSpan(4), value);
        BinaryPrimitives.WriteUInt16LittleEndian(data.AsSpan(8), function);
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(12), parameter1);
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(20), runOn);
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(24), reference);
        BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(28), -1);
        return new RawSubrecord("CTDA", data);
    }

    /// <summary>
    ///     The subrecords of one phase: HNAM, NAM0, the start conditions, NEXT, the completion conditions, NEXT, WNAM,
    ///     an optional FNAM of the given bytes, HNAM.
    /// </summary>
    internal static IEnumerable<RawSubrecord> Phase(string name, byte[]? flags = null,
        IEnumerable<RawSubrecord>? start = null, IEnumerable<RawSubrecord>? completion = null)
    {
        yield return Empty("HNAM");
        yield return Z("NAM0", name);
        foreach (var condition in start ?? [])
        {
            yield return condition;
        }

        yield return Empty("NEXT");
        foreach (var condition in completion ?? [])
        {
            yield return condition;
        }

        yield return Empty("NEXT");
        yield return U32("WNAM", 350);
        if (flags is not null)
        {
            yield return Sub("FNAM", flags);
        }

        yield return Empty("HNAM");
    }

    /// <summary>
    ///     One action: the opening ANAM with its type, ALID 0, INAM, SNAM, ENAM, the fields, the closing ANAM.
    /// </summary>
    internal static IEnumerable<RawSubrecord> Action(ushort type, uint storedIndex, uint startPhase, uint endPhase,
        params RawSubrecord[] fields)
    {
        yield return U16("ANAM", type);
        yield return I32("ALID", 0);
        yield return U32("INAM", storedIndex);
        yield return U32("SNAM", startPhase);
        yield return U32("ENAM", endPhase);
        foreach (var field in fields)
        {
            yield return field;
        }

        yield return Empty("ANAM");
    }

    /// <summary>The sample scene's FormID: quest 01000700 TestQuest, alias 0 TestAlias, scene FNAM 0x20.</summary>
    internal const uint SampleScene = 0x01000800;

    /// <summary>
    ///     The sample plugin of the gate and CLI tests: a quest with one alias; a scene of three phases where two
    ///     Dialogue actions start in phase 0 (a block), a Player Dialogue action runs in phase 1 (positive: no answer;
    ///     negative: TSCE this scene, INTV 1, the action's own phase; neutral: the player INFO stores ENAM 0x0005 and
    ///     the answer 0x0040; question: TSCE this scene, INTV 0), and a Dialogue action in phase 2; plus a topic no
    ///     scene names whose INFO 01000A30 stores RNAM "Hi" and DNAM 01000A03 and no NAM1.
    /// </summary>
    internal static RecordCollection SamplePlugin(BethesdaGame game)
    {
        const uint quest = 0x01000700;
        var records = new List<Record>
        {
            new("QUST", quest, 0, [Z("EDID", "TestQuest"), U32("ALST", 0), Z("ALID", "TestAlias")])
        };
        var topicToInfos = new Dictionary<uint, List<uint>>();

        void Topic(uint topic, params (uint FormId, uint Flags, RawSubrecord[] Subrecords)[] infos)
        {
            records.Add(new Record("DIAL", topic, 0,
                [U32("QNAM", quest), Sub("DATA", SceneTopicData), Sub("SNAM", "SCEN"u8.ToArray())]));
            topicToInfos[topic] = [.. infos.Select(info => info.FormId)];
            records.AddRange(infos.Select(info => new Record("INFO", info.FormId, info.Flags, info.Subrecords)));
        }

        Topic(0x01000901, (0x01000A01, 0, [Z("NAM1", "Line A")]));
        Topic(0x01000902, (0x01000A02, 0, [Z("NAM1", "Line B")]));
        Topic(0x01000903, (0x01000A03, 0, [Z("NAM1", "Goodbye.")]));
        Topic(0x01000911, (0x01000A11, 0, [Z("RNAM", "Sure"), Z("NAM1", "Sure thing.")]));
        Topic(0x01000912, (0x01000A12, 0, [Z("RNAM", "No"), Z("NAM1", "No way.")]));
        Topic(0x01000913, (0x01000A13, 0, [U16("ENAM", 0x0005), Z("RNAM", "Maybe"), Z("NAM1", "Maybe later.")]));
        Topic(0x01000914, (0x01000A14, 0, [Z("RNAM", "Why?"), Z("NAM1", "Why?")]));
        Topic(0x01000921);
        Topic(0x01000922, (0x01000A22, 0,
            [Z("NAM1", "Please reconsider."), U32("TSCE", SampleScene), U32("INTV", 1)]));
        Topic(0x01000923, (0x01000A23, 0, [U16("ENAM", 0x0040), Z("NAM1", "Then we are done.")]));
        Topic(0x01000924, (0x01000A24, 0, [Z("NAM1", "Because."), U32("TSCE", SampleScene), U32("INTV", 0)]));
        Topic(0x01000930, (0x01000A30, 0, [Z("RNAM", "Hi"), U32("DNAM", 0x01000A03)]));

        records.Add(new Record("SCEN", SampleScene, 0,
        [
            Z("EDID", "TestScene"),
            U32("FNAM", 0x20),
            .. Phase("Start"),
            .. Phase("Choice"),
            .. Phase("End"),
            .. Action(0, 1, 0, 0, U32("DATA", 0x01000901)),
            .. Action(0, 2, 0, 0, U32("DATA", 0x01000902)),
            .. Action(3, 3, 1, 1,
                U32("PTOP", 0x01000911), U32("NTOP", 0x01000912), U32("NETO", 0x01000913), U32("QTOP", 0x01000914),
                U32("NPOT", 0x01000921), U32("NNGT", 0x01000922), U32("NNUT", 0x01000923), U32("NQUT", 0x01000924)),
            .. Action(0, 4, 2, 2, U32("DATA", 0x01000903)),
            U32("PNAM", quest)
        ]));
        return Parse(game, records, topicToInfos);
    }

    /// <summary>
    ///     Lays the records out one after another, each with a 24-byte header, and parses them through the
    ///     schema-driven parser for <paramref name="game" />; the INFO-to-topic map is what the scanner would build
    ///     from the topic children groups. The collection's Game is set as RecordParser sets it after the schema parse.
    /// </summary>
    internal static RecordCollection Parse(BethesdaGame game, IReadOnlyList<Record> records,
        Dictionary<uint, List<uint>> topicToInfos)
    {
        var file = new List<byte>();
        var detected = new List<DetectedMainRecord>();
        foreach (var record in records)
        {
            var body = new List<byte>();
            foreach (var sub in record.Subrecords)
            {
                body.AddRange(Encoding.ASCII.GetBytes(sub.Signature));
                var size = new byte[2];
                BinaryPrimitives.WriteUInt16LittleEndian(size, checked((ushort)sub.Data.Length));
                body.AddRange(size);
                body.AddRange(sub.Data);
            }

            var header = new byte[24];
            Encoding.ASCII.GetBytes(record.Type).CopyTo(header, 0);
            BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(4), (uint)body.Count);
            BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(8), record.Flags);
            BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(12), record.FormId);
            detected.Add(new DetectedMainRecord(record.Type, (uint)body.Count, record.Flags, record.FormId, file.Count,
                false));
            file.AddRange(header);
            file.AddRange(body);
        }

        var bytes = file.ToArray();
        var scan = new EsmRecordScanResult { Game = game, MainRecords = detected, TopicToInfoMap = topicToInfos };
        var context = new RecordParserContext(scan, null, new ByteArrayMemoryAccessor(bytes), bytes.Length, null);
        return new SchemaDrivenRecordParser(context, []).ParseAll() with { Game = game };
    }
}
