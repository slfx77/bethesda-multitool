using System.Text;
using BethesdaMultitool.Core.Formats.Esm.Localization;
using BethesdaMultitool.Core.Formats.Esm.RecordModel;
using BethesdaMultitool.Core.Formats.Esm.RecordModel.Decoding;
using BethesdaMultitool.Core.Games;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Esm.RecordModel;

/// <summary>
///     Fallout 4 and Fallout 76 GMST DATA in the schema decoder (VIEWS-FO4-REST): the arm is chosen by the EDID's
///     first character (xEdit's wbGMSTUnionDecider), so a string setting of a localized plugin resolves through the
///     plugin's own .STRINGS like every other lstring, and a numeric one shows its number. The records are the real
///     generated layouts decoded the way DecodedTreeSource decodes them (game, plugin tables); the ids and values are
///     Fallout4.esm's (sOk 000D4DDF holds string id 0x0000A16A, "OK"; fBarterSellMax 00249BBD holds 0.8). The near
///     miss is HEAD's reading, which every other game keeps: DATA as four raw bytes.
/// </summary>
public class Fallout4GameSettingDecodeTests
{
    private const uint OkId = 0x0000A16A;

    private static readonly LocalizedStringTables Tables = LocalizedStringTables.Create(
        new Dictionary<uint, string> { [OkId] = "OK" },
        new Dictionary<uint, string> { [OkId] = "A DLSTRINGS entry" },
        new Dictionary<uint, string>(),
        false);

    [Theory]
    [InlineData(BethesdaGame.Fallout4)]
    [InlineData(BethesdaGame.Fallout76)]
    public void StringSetting_ResolvesThroughThePluginsStrings(BethesdaGame game)
    {
        var value = Value(Decode(game, "sOk", Le(OkId), Tables));

        Assert.Equal("OK", value.Value);
        Assert.Equal(OkId, value.RawValue);
        Assert.Equal(LStringKind.Strings, value.StringTable);
        Assert.Equal("DATA", value.Signature);
        Assert.False(value.IsRaw);
        // Near miss: the DLSTRINGS table holds the same id with other text; the loader class reads .STRINGS.
        Assert.Equal("A DLSTRINGS entry", Tables.Resolve(OkId, LStringKind.DlStrings));
    }

    [Fact]
    public void StringSetting_IdZero_IsEmpty_AndAnUnknownIdShowsTheEngineLiteral()
    {
        Assert.Equal(string.Empty, Value(Decode(BethesdaGame.Fallout4, "sEmpty", Le(0), Tables)).Value);
        Assert.Equal("LOOKUP FAILED! (.STRINGS 0x00000099)",
            Value(Decode(BethesdaGame.Fallout4, "sMissing", Le(0x99), Tables)).Value);
    }

    [Fact]
    public void HeadReading_StaysForOtherGames_AndForAStringWithoutTables()
    {
        // Oblivion keeps HEAD's raw DATA (the decider is Skyrim, Fallout 4 and Fallout 76 only since SK-VIEWS-2;
        // SkyrimGameSettingDecodeTests): what every Fallout 4 GMST showed before this package.
        var oblivion = Value(Decode(BethesdaGame.Oblivion, "sOk", Le(OkId), Tables));
        Assert.True(oblivion.IsRaw);
        Assert.Equal("<4 bytes>", oblivion.Value);
        Assert.Null(oblivion.StringTable);

        // A Fallout 4 string setting without tables stays raw, as before (a non-localized plugin stores the text).
        var withoutTables = Value(Decode(BethesdaGame.Fallout4, "sOk", Le(OkId), null));
        Assert.True(withoutTables.IsRaw);
        Assert.Equal("<4 bytes>", withoutTables.Value);

        // Only a four-byte DATA is decoded: an inline string stays raw even with tables.
        var inline = Value(Decode(BethesdaGame.Fallout4, "sOk", [.. Encoding.ASCII.GetBytes("OK"), 0], Tables));
        Assert.True(inline.IsRaw);
    }

    [Fact]
    public void NumericSettings_TakeTheirArms()
    {
        // fBarterSellMax 00249BBD stores CD CC 4C 3F: 0.8. Near miss: the same bits as an integer.
        var single = Value(Decode(BethesdaGame.Fallout4, "fBarterSellMax", [0xCD, 0xCC, 0x4C, 0x3F], Tables));
        Assert.Equal("0.8", single.Value);
        Assert.IsType<float>(single.RawValue);
        Assert.NotEqual("1061997773", single.Value);

        Assert.Equal("-5", Value(Decode(BethesdaGame.Fallout4, "iSetting", Le(unchecked((uint)-5)), null)).Value);
        Assert.Equal("1", Value(Decode(BethesdaGame.Fallout76, "bSetting", Le(1), null)).Value);

        // 'u': Fallout 76 reads the U32 arm; Fallout 4's schema has none, so it reads the S32, as xEdit does.
        Assert.Equal("4294967295", Value(Decode(BethesdaGame.Fallout76, "uSetting", Le(uint.MaxValue), null)).Value);
        Assert.Equal("-1", Value(Decode(BethesdaGame.Fallout4, "uSetting", Le(uint.MaxValue), null)).Value);
    }

    [Fact]
    public void TheDeciderReadsTheFirstCharacter_CaseSensitive()
    {
        // A capital S is no string setting: xEdit's default arm, the S32 (0x0000A16A is 41322).
        var capital = Value(Decode(BethesdaGame.Fallout4, "SOk", Le(OkId), Tables));
        Assert.Equal("41322", capital.Value);
        Assert.Null(capital.StringTable);

        // No EDID: the default arm too.
        var schema = EsmSchemas.IndexForGame(BethesdaGame.Fallout4)!["GMST"];
        var noEditorId = SchemaRecordDecoder.Decode(schema, [new RawSubrecord("DATA", Le(OkId))],
            game: BethesdaGame.Fallout4, localizedStrings: Tables);
        Assert.Equal("41322", Value(noEditorId).Value);
    }

    private static IReadOnlyList<DecodedNode> Decode(
        BethesdaGame game, string editorId, byte[] data, LocalizedStringTables? tables)
    {
        var schema = EsmSchemas.IndexForGame(game)!["GMST"];
        return SchemaRecordDecoder.Decode(schema,
            [new RawSubrecord("EDID", [.. Encoding.ASCII.GetBytes(editorId), 0]), new RawSubrecord("DATA", data)],
            game: game, localizedStrings: tables);
    }

    private static DecodedNode Value(IReadOnlyList<DecodedNode> tree)
    {
        return Assert.Single(tree, node => node.Signature == "DATA");
    }

    private static byte[] Le(uint value)
    {
        return [(byte)value, (byte)(value >> 8), (byte)(value >> 16), (byte)(value >> 24)];
    }
}
