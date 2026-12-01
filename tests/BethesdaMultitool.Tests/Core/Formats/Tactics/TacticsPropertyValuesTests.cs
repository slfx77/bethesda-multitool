using System.Buffers.Binary;
using System.Text;
using BethesdaMultitool.Core.Formats.Tactics;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Tactics;

/// <summary>
///     The payload rules of the <c>&lt;esh&gt;</c> type codes (TacticsPropertyValues, TAC-RECORDS-2), each payload
///     written byte by byte here: the registration helpers' codes 1 (flag), 2 (float), 3 (integer), 4 and 8 (text),
///     the color, frame and rect sizes, the qualified number 18 of FUN_005ec730, the two-string 20, type 11's length and
///     body, and raw bytes for everything else. Each test carries the near miss a wrong rule would pass.
/// </summary>
public sealed class TacticsPropertyValuesTests
{
    [Fact]
    public void AFlag_IsYesOrNo_AndAnyOtherByteStaysTheStoredNumber()
    {
        // Retail stores 229 in Is RecruitMaster and 255 in Is QuarterMaster on 17 templates each. Near miss: a
        // "not zero" rule calls 229 true, which nothing read says the game does.
        Assert.True(Scalar(Property(1, [1])) is true);
        Assert.True(Scalar(Property(1, [0])) is false);
        Assert.Equal((byte)229, Scalar(Property(1, [229])));
        Assert.Equal(TacticsValueKind.Raw, Decode(Property(1, [1, 0])).Kind);
    }

    [Fact]
    public void AFloat_AndAnInteger_ReadByTheirCodes()
    {
        // The test class registers rtest with the float helper and a default of 3.5 (0x40600000). Near miss: the
        // same four bytes as an integer, 1,080,033,280; and -50 as an unsigned 4,294,967,246.
        Assert.Equal(3.5f, Scalar(Property(2, U32(0x4060_0000))));
        Assert.Equal(-50, Scalar(Property(3, U32(unchecked((uint)-50)))));
        Assert.Equal(TacticsValueKind.Raw, Decode(Property(3, [1, 0, 0])).Kind);
    }

    [Fact]
    public void AText_IsItsLengthAndBytes_InEitherEncoding()
    {
        // Near misses: the payload read as raw ASCII keeps the four length bytes ("\u0006\0\0\0Raider"); a wide text
        // read as ASCII is "R\0a\0...".
        Assert.Equal("Raider", Scalar(Property(4, Text("Raider"))));
        Assert.Equal("sprites/raider.spr", Scalar(Property(8, Text("sprites/raider.spr"))));
        Assert.Equal("Raider", Scalar(Property(9, [.. U32(0x8000_0006), .. Encoding.Unicode.GetBytes("Raider")])));
        Assert.Equal(TacticsValueKind.Raw, Decode(Property(4, [.. U32(7), .. "Raider"u8])).Kind);
    }

    [Fact]
    public void AText_ThatHoldsAWholeEntityFile_IsThatEntity()
    {
        // Retail Hand1, Armour, Inventory and the like are code 4 and hold <entity> + class + <esh>. Near miss: the
        // text "<entity>\0..." with its binary bag.
        var entity = TacticsSyntheticBytes.Concat(
            TacticsSyntheticBytes.Tag("entity", "2"),
            TacticsSyntheticBytes.Ascii("Weapon"),
            TacticsSyntheticBytes.TextBag(("EntPath", "entities/weapons/pistol.ent")));

        var value = Decode(Property(4, [.. U32((uint)entity.Length), .. entity]));

        Assert.Equal(TacticsValueKind.Entity, value.Kind);
        Assert.Equal("Weapon", value.Entity!.Kind);
        Assert.Equal("EntPath", Assert.Single(value.Entity.Properties).Name);

        // At the depth limit the same payload is only its text.
        Assert.Equal(TacticsValueKind.Scalar,
            TacticsPropertyValues.Decode(Property(4, [.. U32((uint)entity.Length), .. entity]),
                TacticsPropertyValues.MaximumDepth).Kind);
    }

    [Fact]
    public void AColor_AFrame_AndARect_AreTheirNumbers()
    {
        // Near misses: a rect read as floats (NaN for -13), a frame without its translation row.
        Assert.Equal("1, 0.5, 0.25", Scalar(Property(5, [.. F32(1), .. F32(0.5f), .. F32(0.25f)])));
        Assert.Equal("1 0 0; 0 1 0; 0 0 1; 10 32 5", Scalar(Property(13,
        [
            .. F32(1), .. F32(0), .. F32(0), .. F32(0), .. F32(1), .. F32(0), .. F32(0), .. F32(0), .. F32(1),
            .. F32(10), .. F32(32), .. F32(5)
        ])));
        Assert.Equal("-13, -74, 15, -2",
            Scalar(Property(14, [.. I32(-13), .. I32(-74), .. I32(15), .. I32(-2)])));
        Assert.Equal(TacticsValueKind.Raw, Decode(Property(14, I32(-13))).Kind);
    }

    [Fact]
    public void AQualifiedNumber_IsItsModeAndNumber()
    {
        // FUN_005ec730: mode 0 tests "less than", 1 "more than", 2 "equal", against a number drawn between the two
        // shorts; any other mode fails. Near misses: mode 1 read as "<"; mode 3 read as "="; one short of a range lost.
        Assert.Equal("> 0", Scalar(Property(18, [1, 0, 0, 0, 0])));
        Assert.Equal("< 60", Scalar(Property(18, [0, 60, 0, 60, 0])));
        Assert.Equal("= 1", Scalar(Property(18, [2, 1, 0, 1, 0])));
        Assert.Equal("< 2..5", Scalar(Property(18, [0, 5, 0, 2, 0])));
        Assert.Equal(TacticsValueKind.Raw, Decode(Property(18, [3, 1, 0, 1, 0])).Kind);
    }

    [Fact]
    public void ATextPair_IsBothTexts()
    {
        // Retail Quantity conditions' "type": "Deaths" then "smallGuns". Near miss: the first text alone, or a pair
        // with a byte after it.
        Assert.Equal("Deaths; smallGuns", Scalar(Property(20, [.. Text("Deaths"), .. Text("smallGuns")])));
        Assert.Equal(TacticsValueKind.Raw, Decode(Property(20, [.. Text("Deaths"), .. Text("smallGuns"), 0])).Kind);
    }

    [Fact]
    public void ABlock_IsANestedBag_NothingOrItsRawBody()
    {
        var bag = TacticsSyntheticBytes.Concat(
            TacticsSyntheticBytes.Tag("esh", "1"),
            TacticsSyntheticBytes.U32(1),
            TacticsSyntheticBytes.Ascii("strength"),
            TacticsSyntheticBytes.U32(3),
            TacticsSyntheticBytes.U32(4),
            TacticsSyntheticBytes.U32(6));

        var nested = Decode(Property(11, [.. U32((uint)bag.Length), .. bag]));
        Assert.Equal(TacticsValueKind.Block, nested.Kind);
        Assert.Equal("strength", Assert.Single(nested.Children!).Name);

        Assert.Equal(TacticsValueKind.Empty, Decode(Property(11, U32(0))).Kind);

        // The binary esbin state: the body without its length. Near miss: the payload whole, length included.
        var state = Decode(Property(11, [.. U32(10), .. "<actor>\02\0"u8]));
        Assert.Equal(TacticsValueKind.Raw, state.Kind);
        Assert.Equal("<actor>\02\0"u8.ToArray(), state.Raw.ToArray());

        // A length that does not fill the payload: the payload whole.
        Assert.Equal(14, Decode(Property(11, [.. U32(9), .. "<actor>\02\0"u8])).Raw.Length);

        // At the depth limit a nested bag stays bytes.
        Assert.Equal(TacticsValueKind.Raw,
            TacticsPropertyValues.Decode(Property(11, [.. U32((uint)bag.Length), .. bag]),
                TacticsPropertyValues.MaximumDepth).Kind);
    }

    [Fact]
    public void AnUnknownCode_StaysRaw_AndARawPayloadWritesItsCodeAndBytes()
    {
        // Code 6 (Hair, Team, Base, Skin: 20 bytes) is read by no rule. Near miss: read as five floats.
        byte[] hair = [.. F32(0), .. F32(0), .. F32(0), .. F32(1), .. F32(1)];
        var value = Decode(Property(6, hair));
        Assert.Equal(TacticsValueKind.Raw, value.Kind);

        var raw = new TacticsRawPayload(6, value.Raw.ToArray());
        Assert.Equal("[6] 00 00 00 00 00 00 00 00 00 00 00 00 00 00 80 3F 00 00 80 3F", raw.ToString());
        Assert.Equal(new TacticsRawPayload(6, [.. hair]), raw);
        Assert.NotEqual(new TacticsRawPayload(17, [.. hair]), raw);
        Assert.Equal("[11] " + string.Join(' ', Enumerable.Repeat("00", TacticsRawPayload.ShownBytes)) + " ... (40)",
            new TacticsRawPayload(11, new byte[40]).ToString());
    }

    private static TacticsProperty Property(uint type, byte[] payload)
    {
        return new TacticsProperty("p", type, payload);
    }

    private static TacticsPropertyValue Decode(TacticsProperty property)
    {
        return TacticsPropertyValues.Decode(property);
    }

    private static object? Scalar(TacticsProperty property)
    {
        var value = TacticsPropertyValues.Decode(property);
        Assert.Equal(TacticsValueKind.Scalar, value.Kind);
        return value.Scalar;
    }

    private static byte[] Text(string text)
    {
        return [.. U32((uint)text.Length), .. Encoding.ASCII.GetBytes(text)];
    }

    private static byte[] U32(uint value)
    {
        var bytes = new byte[4];
        BinaryPrimitives.WriteUInt32LittleEndian(bytes, value);
        return bytes;
    }

    private static byte[] I32(int value)
    {
        var bytes = new byte[4];
        BinaryPrimitives.WriteInt32LittleEndian(bytes, value);
        return bytes;
    }

    private static byte[] F32(float value)
    {
        var bytes = new byte[4];
        BinaryPrimitives.WriteSingleLittleEndian(bytes, value);
        return bytes;
    }
}
