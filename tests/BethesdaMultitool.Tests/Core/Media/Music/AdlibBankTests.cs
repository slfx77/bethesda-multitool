using System.Buffers.Binary;
using BethesdaMultitool.Core.Media.Music;
using Xunit;
using static BethesdaMultitool.Tests.Core.Media.Music.HmiOpl2DriverFixture;

namespace BethesdaMultitool.Tests.Core.Media.Music;

/// <summary>
///     <see cref="AdlibBank" /> on the made-up banks of <see cref="HmiOpl2DriverFixture" />: the driver's in-place
///     conversion (fmmidi.com 0xD37; report rule 1.1), its bound (records below <c>used - 2</c>, 0xD68..0xD7A) and its
///     refusals. Expected bytes come from the raw fields by hand (receipts/scripts/driver_synthetic.py's converted(),
///     which shares no code with the prototype's Bank) and equal the validated prototype's records
///     (receipts/out/driver_synthetic.txt).
/// </summary>
public sealed class AdlibBankTests
{
    [Fact]
    public void Parse_ConvertsTheRecordsBelowUsedMinus2_InPlace()
    {
        var bank = Melodic();
        Assert.Equal(127, bank.DeclaredRecords);
        Assert.Equal(128, bank.RecordCount);
        Assert.Equal(125, bank.ConvertedRecords);
        Assert.Equal(0x1Cu, bank.NamesOffset);
        Assert.Equal(0x61Cu, bank.RecordsOffset);

        // record 0 (q = 5): M20 66, M40 63, M60 EF, M80 59, C0 0A at their own offsets, the rest of the bytes raw
        Assert.Equal("0000630605ef59010f09236601000a990600d3a701030719b60001000102",
            Convert.ToHexStringLower(bank.Record(0)));
        Assert.Equal("0000380900f8880008083819000101680200d80801080828220000000001",
            Convert.ToHexStringLower(bank.Record(3)));
        Assert.True(bank.IsConverted(124));
        Assert.False(bank.IsConverted(125));
    }

    [Fact]
    public void Parse_IsUnmasked_AFieldWiderThanItsBitsSpillsIntoItsNeighbour()
    {
        // record 1's modulator MULT is 0x13 (KSR 0): unmasked, AM 1 | VIB 1 | 0x13 = 0xD3; near miss masked = 0xC3
        var record = Melodic().Record(1);
        Assert.Equal(0xD3, record[AdlibBank.Modulator20]);
        Assert.NotEqual(0xC3, record[AdlibBank.Modulator20]);
    }

    [Fact]
    public void Records125To127_StayRaw()
    {
        // the loop stops at k < used - 2 = 125: records 125 and 126 (declared) and 127 (past the declared count) keep
        // the file's bytes; near miss "convert every declared record" would rewrite 125 and 126
        var raw = BankBytes(drum: false);
        var bank = Melodic();
        for (uint p = 125; p < 128; p++)
        {
            Assert.Equal(raw.AsSpan(0x61C + 30 * (int)p, 30).ToArray(), bank.Record(p).ToArray());
        }

        Assert.NotEqual(raw.AsSpan(0x61C + 30 * 124, 30).ToArray(), bank.Record(124).ToArray());
        var refusal = Assert.Throws<NotSupportedException>(() => bank.Record(128).ToArray());
        Assert.Contains("record 128 is past", refusal.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void NameEntryByte2_IsADrumKeysPitch()
    {
        var drum = Drum();
        Assert.Equal(Pitch(40), drum.NameEntryByte(40, 2));
        Assert.Equal(44, drum.NameEntryByte(40, 2));
        Assert.Equal(1, Melodic().NameEntryByte(40, 2));
        Assert.Throws<NotSupportedException>(() => drum.NameEntryByte(1000, 2));
    }

    [Fact]
    public void Parse_RefusesWhatIsNotAnAdLibBank()
    {
        var bytes = BankBytes(drum: false);
        bytes[2] = (byte)'X';
        Assert.Throws<InvalidDataException>(() => AdlibBank.Parse(bytes));

        var past = BankBytes(drum: false);
        BinaryPrimitives.WriteUInt32LittleEndian(past.AsSpan(16), (uint)past.Length + 1);
        Assert.Throws<InvalidDataException>(() => AdlibBank.Parse(past));

        var tiny = BankBytes(drum: false);
        BinaryPrimitives.WriteUInt16LittleEndian(tiny.AsSpan(8), 1);
        Assert.Contains("declares 1 records", Assert.Throws<NotSupportedException>(() => AdlibBank.Parse(tiny)).Message,
            StringComparison.Ordinal);
    }

    [Fact]
    public void FromInstallFile_RefusesABankOffTheAllowlist()
    {
        // the made-up bank parses, but it is not the installed MELODIC.BNK: refused by SHA-256, naming both hashes
        var refusal = Assert.Throws<NotSupportedException>(
            () => AdlibBank.FromInstallFile(BankBytes(drum: false), AdlibBank.MelodicFileName));
        Assert.Contains(MelodicSha256, refusal.Message, StringComparison.Ordinal);
        Assert.Contains(AdlibBank.MelodicInstallSha256, refusal.Message, StringComparison.Ordinal);
        Assert.Throws<NotSupportedException>(() => AdlibBank.FromInstallFile(BankBytes(drum: false), "OTHER.BNK"));
    }
}
