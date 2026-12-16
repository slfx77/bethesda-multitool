using System.Text;
using BethesdaMultitool.Core.Formats.Oodle;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Oodle;

/// <summary>
///     Streams of invented text, one for each kind of block and array that <see cref="KrakenDecoder" /> reads. A script
///     of our own encoded them from the written layout, and the prototype that the decoder was measured against reads
///     them too.
/// </summary>
public sealed class KrakenDecoderTests
{
    private const string Sentence =
        "The caravan left at dawn. The caravan came back at dusk, and the guards told of a caravan that never left.";

    private static readonly string Long = Sentence + new string('-', 300) + Sentence[..60] + new string('=', 500) + " An end.";

    private static readonly string WithRuns = Sentence[..2] + "---" + Sentence[2..26] + new string('-', 148) + Sentence[26..90];

    /// <summary>What each stream unpacks to, and its bytes.</summary>
    private static readonly Dictionary<string, (string Text, string Packed)> Streams = new()
    {
        ["StoredBlock"] = (Sentence,
            "CC06546865206361726176616E206C656674206174206461776E2E20546865206361726176616E2063616D6520626163" +
            "6B206174206475736B2C20616E64207468652067756172647320746F6C64206F662061206361726176616E2074686174" +
            "206E65766572206C6566742E"),
        ["FilledBlock"] = (new string('*', 64),
            "8C0607FFFF2A"),
        ["HuffmanListed"] = (Sentence,
            "8C0600005D2001A4005905D901646E4D9EB6D668DCDB23BD2EACADD1B44768A95AEB7D73AEB4B3316638C280120017AE" +
            "5EA5732C8558B25BE467650D57557A9EA94993C5856BA5E0C5C6E6F4479A28B2173498314B03EF428BF7D77FFD93520E" +
            "122963"),
        ["HuffmanPacked"] = (Sentence,
            "8C0600004C2001A40048916683CB76D5B6867864675702A0306A2C12003BA959A56D348568B253F86B659D5495A76FAE" +
            "4597C54EAAB9E0C1C691CC5B5A287C167458314D0DCF428BFBD67FEB8B5C3E1C29A3"),
        ["HuffmanTwice"] = (Sentence,
            "8C060000554001A400518166800D825166644A53219E1919860D45801D000009003BA959A56D34856832AE4597C54EAA" +
            "B9000BD67FEB8B5C3E1C29A30A000F368E64DED242E1B300BF28F4DCD01483450700DF4F2AA93ACAD7F0A7"),
        ["TansPacked"] = (Sentence,
            "8C060000541001A40050122CD0D4324525494A29219E1919860D45F08CDA914C7B54C311E35F55A5BB4C4C806A14F174" +
            "EB65A55FD11BC694003EE8504B0AD30F390CA46A539275B7183B716440CC431305DAA2330E878F28456A"),
        ["TansListed"] = ("abracadabra abracadabra abracadabra",
            "8C0600001E100088001A08A40E633B2018ACE406101CBAED02BD4FAD03024320F2034723"),
        ["Runs"] = (WithRuns,
            "8C060000683003C00064002D546865206361726176616E206C656674206174206461776E2E2054686520636172617661" +
            "6E2063616D65206261636B206174206475736B2C20616E64207468652067756172647320746F6C64206F662061206361" +
            "726176616E200002000918153D01"),
        ["RunsInnerArray"] = (WithRuns,
            "8C060000523003C0004E2001680041917583E6EB5AD5A1943233C5C0880C9A8B10007368B0CB73A5CB42F0E2EDE85C8F" +
            "3400CD94013FA1C1BD9DF54D59E87DC0945D3BE5E7C453F2614A669695575D2B0002000918153D01"),
        ["Several"] = (Sentence + new string('=', 40),
            "8C06000061500244005D0300000A5468652063617261766120017C0044916683CFDB56BA19E1919E5C0880C1A8B01000" +
            "E1F0E35A3CE79D738B44DF0B45D158543D537B2B0A5164B7F0696995A14C1FBE0309EF0A1695FD06BB587C17150C1C59" +
            "5430009C00013D"),
        ["CopiesPlain"] = (Long,
            "8C0600008B800089546865206361726100005922F909000904F413AA000600F8FC11FA0EBFFB04AA01F3430814FCFDFE" +
            "000D06FF001107F3BFF114F3520112B30F4F0A03BD0446BFED1107F40F000C0413FA520ECCB90DC9CCB6BFFF1DC9D5D8" +
            "1DD6C8DCE30431E3283127F18008EB40CFDFCFFFFC7F00000602070C01001E80090F041A0706FF2B05FF120A808023A8" +
            "62"),
        ["CopiesScaled"] = (Long,
            "8C06000079880077546865206361726100004B76616E206C656674206174206461776E2E206D65206261636B75736B2C" +
            "20616E64207468652067756172647320746F6C64206F66206174686174206E657665722E2D3D20416E20656E642E8008" +
            "EB40CFDFCFFEFC7D8080061011171C012C80070F041A07FF2BFF8B6023F179"),
        ["CopiesLowParts"] = (Long,
            "8C0600008080007E546865206361726100004B22F909000904F413AA000600F8FC11FA0EBFFB04AA01F3430814FCFDFE" +
            "000D06FF001107F3BFF114F3520112B30F4F0A03BD0446BFED1107F40F000C0413FA520ECC1DE3212DB24509F6CA8008" +
            "EB40CFDFCFFEFC7D83800606070A0F001D800602030001010280070F041A07FF2BFFDBC0486A")
    };

    public static TheoryData<string> Names => [.. Streams.Keys];

    [Theory]
    [MemberData(nameof(Names))]
    public void ReadsEachKindOfBlock(string name)
    {
        var (text, packed) = Streams[name];
        var output = new byte[text.Length];

        KrakenDecoder.Decode(Convert.FromHexString(packed), output);

        Assert.Equal(text, Encoding.ASCII.GetString(output));
    }

    [Fact]
    public void CopiesFromMoreThanEightMegabytesBack()
    {
        // Thirty-three blocks of one byte each, then a copy of forty bytes from the first of them.
        const int block = 0x40000;
        var stream = "8C0607FFFF61" + string.Concat(Enumerable.Repeat("8C0607FFFF62", 32)) +
                     "8C06000018880016000004454E44218001FF000001F2800200174040C080";
        var output = new byte[33 * block + 44];

        KrakenDecoder.Decode(Convert.FromHexString(stream), output);

        Assert.Equal((byte)'a', output[block - 1]);
        Assert.Equal((byte)'b', output[block]);
        Assert.Equal("END" + new string('a', 40) + "!", Encoding.ASCII.GetString(output.AsSpan(33 * block)));
    }

    [Theory]
    [MemberData(nameof(Names))]
    public void RefusesAStreamThatIsCutOrTooLong(string name)
    {
        var (text, hex) = Streams[name];
        var packed = Convert.FromHexString(hex);
        for (var length = 0; length < packed.Length; length++)
        {
            Assert.Throws<InvalidDataException>(() => KrakenDecoder.Decode(packed.AsSpan(0, length), new byte[text.Length]));
        }

        Assert.Throws<InvalidDataException>(() => KrakenDecoder.Decode((byte[])[.. packed, 0], new byte[text.Length]));
    }

    [Theory]
    [MemberData(nameof(Names))]
    public void ReportsDamageAsDamage(string name)
    {
        var (text, hex) = Streams[name];
        for (var bit = 0; bit < hex.Length * 4; bit++)
        {
            var packed = Convert.FromHexString(hex);
            packed[bit / 8] ^= (byte)(1 << (bit % 8));
            try
            {
                KrakenDecoder.Decode(packed, new byte[text.Length]);
            }
            catch (InvalidDataException)
            {
                // A changed bit may still give readable data; anything but this exception fails the test.
            }
        }
    }

    [Theory]
    [InlineData("8C0A", "Not a Kraken block")]
    [InlineData("8C060BFFFF00", "Unknown kind of Kraken block")]
    public void NamesWhatItDoesNotRead(string hex, string message)
    {
        var error = Assert.Throws<InvalidDataException>(() => KrakenDecoder.Decode(Convert.FromHexString(hex), new byte[64]));

        Assert.StartsWith(message, error.Message, StringComparison.Ordinal);
    }
}
