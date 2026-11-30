using System.Text;
using BethesdaMultitool.Core.Formats.Esm.Localization;
using BethesdaMultitool.Core.Formats.Esm.RecordModel;
using BethesdaMultitool.Core.Formats.Esm.RecordModel.Decoding;
using BethesdaMultitool.Core.Games;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Esm.RecordModel;

/// <summary>
///     Skyrim GMST DATA in the schema decoder (SK-VIEWS-2): the arm is chosen by the EDID's first character, xEdit's
///     wbGMSTUnionDecider as it reads Skyrim ('s' the localized string, 'f' the float, 'b' the U32 boolean, 'i' and
///     anything else the S32), as Fallout 4's and Fallout 76's are since VIEWS-FO4-REST. The ids and values are the
///     original Skyrim.esm's (SK-VIEWS-2 measure/gmst-pc.txt): sOk 000D4DDF holds string id 41,322 ("Ok" in
///     Skyrim_English.STRINGS), fJumpHeightMin 000ABEF6 holds 76.0, bRegenNPCMagickaDuringCast 000B3D8A holds 0. The
///     'b' case is synthetic, 0xFFFFFFFF in place of that 0: only a word with its top bit set reads differently in the
///     U32 and S32 arms. The iSetting and uSetting words are synthetic too. The Xbox 360 master stores the same words
///     big-endian (1,582 of 1,582 paired settings). The near miss is the reading before: DATA as four raw bytes, which
///     Oblivion keeps.
/// </summary>
public sealed class SkyrimGameSettingDecodeTests
{
    private const uint OkId = 41322;

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void StringSetting_ResolvesThroughThePluginsStrings_InTheRecordsByteOrder(bool bigEndian)
    {
        var tables = LocalizedStringTables.Create(new Dictionary<uint, string> { [OkId] = "Ok" },
            new Dictionary<uint, string>(), new Dictionary<uint, string>(), bigEndian);

        var value = Value(Decode(BethesdaGame.Skyrim, "sOk", Word(OkId, bigEndian), tables, bigEndian));

        Assert.Equal("Ok", value.Value);
        Assert.Equal(OkId, value.RawValue);
        Assert.Equal(LStringKind.Strings, value.StringTable);
        Assert.False(value.IsRaw);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void NumericSettings_TakeTheirArms(bool bigEndian)
    {
        // fJumpHeightMin: 76.0. Near miss: the same bits read as the default arm, an integer.
        var jump = Value(Decode(BethesdaGame.Skyrim, "fJumpHeightMin", Word(0x42980000, bigEndian), null, bigEndian));
        Assert.Equal("76", jump.Value);
        Assert.IsType<float>(jump.RawValue);
        Assert.NotEqual("1117257728", jump.Value);

        // 'b': the U32 Bool arm. Synthetic: the retail setting holds 0, which the S32 arm prints alike, so the word is
        // 0xFFFFFFFF. Near miss: the S32 arm's "-1", which 'u' gives below for the same word.
        Assert.Equal("4294967295", Value(Decode(BethesdaGame.Skyrim, "bRegenNPCMagickaDuringCast",
            Word(uint.MaxValue, bigEndian), null, bigEndian)).Value);
        // 'i': the S32 (a synthetic setting).
        Assert.Equal("-5", Value(Decode(BethesdaGame.Skyrim, "iSetting", Word(unchecked((uint)-5), bigEndian), null,
            bigEndian)).Value);
        // 'u' (a synthetic setting) has no arm of its own in Skyrim (xEdit gives it to Fallout 76 and Starfield only):
        // the S32.
        Assert.Equal("-1", Value(Decode(BethesdaGame.Skyrim, "uSetting", Word(uint.MaxValue, bigEndian), null,
            bigEndian)).Value);
    }

    [Fact]
    public void AStringWithoutTables_AndOtherGames_KeepTheRawData()
    {
        // A Skyrim string setting without the plugin's tables stays raw (a non-localized plugin stores the text).
        var withoutTables = Value(Decode(BethesdaGame.Skyrim, "sOk", Word(OkId, false), null, false));
        Assert.True(withoutTables.IsRaw);
        Assert.Equal("<4 bytes>", withoutTables.Value);

        // Oblivion keeps the raw DATA: the reading Skyrim took before SK-VIEWS-2.
        var oblivion = Value(Decode(BethesdaGame.Oblivion, "fJumpHeightMin", Word(0x42980000, false), null, false));
        Assert.True(oblivion.IsRaw);
        Assert.Equal("<4 bytes>", oblivion.Value);
    }

    private static IReadOnlyList<DecodedNode> Decode(
        BethesdaGame game, string editorId, byte[] data, LocalizedStringTables? tables, bool bigEndian)
    {
        var schema = EsmSchemas.IndexForGame(game)!["GMST"];
        return SchemaRecordDecoder.Decode(schema,
            [new RawSubrecord("EDID", [.. Encoding.ASCII.GetBytes(editorId), 0]), new RawSubrecord("DATA", data)],
            bigEndian, game: game, localizedStrings: tables);
    }

    private static DecodedNode Value(IReadOnlyList<DecodedNode> tree)
    {
        return Assert.Single(tree, node => node.Signature == "DATA");
    }

    private static byte[] Word(uint value, bool bigEndian)
    {
        return bigEndian
            ? [(byte)(value >> 24), (byte)(value >> 16), (byte)(value >> 8), (byte)value]
            : [(byte)value, (byte)(value >> 8), (byte)(value >> 16), (byte)(value >> 24)];
    }
}
