using System.Buffers.Binary;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Character;
using BethesdaMultitool.Core.Formats.Esm.Parsing;
using BethesdaMultitool.Core.Formats.Esm.Parsing.Handlers;
using BethesdaMultitool.Core.Formats.Esm.Records;
using BethesdaMultitool.Core.Formats.Esm.Runtime;
using BethesdaMultitool.Core.Games;
using Xunit;
using static BethesdaMultitool.Tests.Helpers.EsmTestRecordBuilder;

namespace BethesdaMultitool.Tests.Core.Formats.Esm.Parsing;

public sealed class BodyPartDataParsingTests
{
    private const uint FormId = 0x01001234;

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void OrderedPartsRetainAuthoredOrderAndDistinctFields(bool bigEndian)
    {
        var bytes = BuildRecordBytes(FormId, "BPTD", bigEndian,
            ("EDID", NullTermString("OrderedBodyParts")),
            ("MODL", NullTermString("Characters\\Test\\Skeleton.nif")),
            ("BPTN", NullTermString("Head label is not a slot")),
            ("BPNN", NullTermString("FirstDamageNode")),
            ("BPNT", NullTermString("DecoyFirstTarget")),
            ("BPNI", NullTermString("FirstIkStart")),
            ("BPND", PartData(0x81, 14)),
            ("NAM1", []),
            ("NAM4", []),
            ("BPTN", NullTermString("Tail label is not a slot")),
            ("BPNN", NullTermString("SecondDamageNode")),
            ("BPNT", NullTermString("DecoySecondTarget")),
            ("BPNI", NullTermString("SecondIkStart")),
            ("BPND", PartData(0x22, 1)),
            ("NAM1", []),
            ("NAM4", []));

        var parsed = Parse(bytes, bigEndian);

        Assert.True(parsed.HasCompleteOrderedParts);
        Assert.Equal(FormId, parsed.FormId);
        Assert.Equal("OrderedBodyParts", parsed.EditorId);
        Assert.Equal("Characters\\Test\\Skeleton.nif", parsed.ModelPath);
        Assert.Equal(bigEndian, parsed.IsBigEndian);
        Assert.Collection(parsed.OrderedParts,
            part => Assert.Equal(new BodyPartDataPart("Head label is not a slot", "FirstDamageNode", "FirstIkStart", 0x81, 14), part),
            part => Assert.Equal(new BodyPartDataPart("Tail label is not a slot", "SecondDamageNode", "SecondIkStart", 0x22, 1), part));
        Assert.Equal(new[] { "Head label is not a slot", "Tail label is not a slot" }, parsed.PartNames);
        Assert.Equal(new[] { "FirstDamageNode", "SecondDamageNode" }, parsed.NodeNames);
    }

    [Fact]
    public void MissingOptionalNameDoesNotBorrowTheNextPartsName()
    {
        var fields = PartFields();
        fields.RemoveAt(0);
        fields.AddRange(PartFields("Named second part", 2));

        var parsed = Parse(BuildRecordBytes(FormId, "BPTD", false, fields.ToArray()));

        Assert.True(parsed.HasCompleteOrderedParts);
        Assert.Collection(parsed.OrderedParts,
            part => Assert.Equal(new BodyPartDataPart(null, "DamageNode", "IkStartNode", 0x22, 1), part),
            part => Assert.Equal(new BodyPartDataPart("Named second part", "DamageNode", "IkStartNode", 0x22, 2), part));
        Assert.Equal("Named second part", Assert.Single(parsed.PartNames));
        Assert.Equal(new[] { "DamageNode", "DamageNode" }, parsed.NodeNames);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(83)]
    [InlineData(85)]
    public void BpndMustHaveTheExactAuthoredLayout(int length)
    {
        var fields = PartFields();
        var data = PartData(0x22, 1);
        Array.Resize(ref data, length);
        fields[fields.FindIndex(field => field.Signature == "BPND")] = ("BPND", data);

        var parsed = Parse(BuildRecordBytes(FormId, "BPTD", false, fields.ToArray()));

        Assert.False(parsed.HasCompleteOrderedParts);
        Assert.Equal("Authored part", Assert.Single(parsed.PartNames));
        Assert.Equal("DamageNode", Assert.Single(parsed.NodeNames));
    }

    [Theory]
    [InlineData("BPNN")]
    [InlineData("BPNT")]
    [InlineData("BPNI")]
    [InlineData("BPND")]
    [InlineData("NAM1")]
    [InlineData("NAM4")]
    public void MissingRequiredFieldLeavesTheRecordIncomplete(string signature)
    {
        var fields = PartFields();
        fields.RemoveAll(field => field.Signature == signature);

        var parsed = Parse(BuildRecordBytes(FormId, "BPTD", false, fields.ToArray()));

        Assert.False(parsed.HasCompleteOrderedParts);
        Assert.Equal("Authored part", Assert.Single(parsed.PartNames));
    }

    [Theory]
    [InlineData("BPTN")]
    [InlineData("BPNN")]
    [InlineData("BPNT")]
    [InlineData("BPNI")]
    [InlineData("BPND")]
    [InlineData("NAM1")]
    [InlineData("NAM4")]
    public void DuplicateFieldCannotSilentlyReplaceItsFirstOccurrence(string signature)
    {
        var fields = PartFields();
        var index = fields.FindIndex(field => field.Signature == signature);
        fields.Insert(index + 1, fields[index]);

        var parsed = Parse(BuildRecordBytes(FormId, "BPTD", false, fields.ToArray()));

        Assert.False(parsed.HasCompleteOrderedParts);
    }

    [Theory]
    [InlineData(-128)]
    [InlineData(-1)]
    [InlineData(15)]
    [InlineData(127)]
    public void InvalidSignedPartSlotCannotAuthorizeACompleteRecord(int slot)
    {
        var fields = PartFields(slot: unchecked((byte)slot));

        var parsed = Parse(BuildRecordBytes(FormId, "BPTD", false, fields.ToArray()));

        Assert.False(parsed.HasCompleteOrderedParts);
        Assert.Equal("Authored part", Assert.Single(parsed.PartNames));
        Assert.Equal("DamageNode", Assert.Single(parsed.NodeNames));
    }

    [Fact]
    public void DuplicateSlotsRemainIncompleteEvenWhenBothPartsAreOtherwiseValid()
    {
        var fields = PartFields("First part");
        fields.AddRange(PartFields("Second part"));

        var parsed = Parse(BuildRecordBytes(FormId, "BPTD", false, fields.ToArray()));

        Assert.False(parsed.HasCompleteOrderedParts);
        Assert.Equal(new[] { "First part", "Second part" }, parsed.PartNames);
        Assert.Equal(new[] { "DamageNode", "DamageNode" }, parsed.NodeNames);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TruncatedTrailingHeaderOrPayloadCannotLeaveACompletePrefix(bool truncatedPayload)
    {
        var valid = BuildRecordBytes(FormId, "BPTD", false, PartFields().ToArray());
        // A complete prefix followed by either one header byte or BPNN claiming four bytes but carrying two.
        byte[] tail = truncatedPayload ? [0x42, 0x50, 0x4E, 0x4E, 4, 0, 0x58, 0] : [0x42];
        byte[] bytes = [.. valid, .. tail];
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(4), (uint)(bytes.Length - 24));

        var parsed = Parse(bytes);

        Assert.False(parsed.HasCompleteOrderedParts);
        Assert.Equal("Authored part", Assert.Single(parsed.PartNames));
        Assert.Contains("DamageNode", parsed.NodeNames);
    }

    private static List<(string Signature, byte[] Data)> PartFields(string name = "Authored part", byte slot = 1) =>
    [
        ("BPTN", NullTermString(name)),
        ("BPNN", NullTermString("DamageNode")),
        ("BPNT", NullTermString("VatsTarget")),
        ("BPNI", NullTermString("IkStartNode")),
        ("BPND", PartData(0x22, slot)),
        ("NAM1", []),
        ("NAM4", [])
    ];

    private static byte[] PartData(byte flags, byte slot)
    {
        var data = new byte[84];
        // Literal disk offsets; neighboring bytes deliberately disagree with both expected fields.
        data[0] = 0x7E;
        data[3] = 0x55;
        data[4] = flags;
        data[5] = slot;
        data[6] = 0x0B;
        data[7] = 0x44;
        return data;
    }

    private static BodyPartDataRecord Parse(byte[] bytes, bool bigEndian = false)
    {
        var original = bytes.ToArray();
        var header = new DetectedMainRecord("BPTD", (uint)(bytes.Length - 24), 0, FormId, 0, bigEndian);
        var context = new RecordParserContext(new EsmRecordScanResult
        {
            Game = BethesdaGame.FalloutNewVegas,
            MainRecords = [header]
        }, null, new ByteArrayMemoryAccessor(bytes), bytes.Length, null);

        var parsed = Assert.Single(new MiscItemHandler(context).ParseBodyPartData());

        Assert.Equal(original, bytes);
        return parsed;
    }
}
