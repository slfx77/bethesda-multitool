using System.Buffers.Binary;
using System.IO.MemoryMappedFiles;
using BethesdaMultitool.Core.Formats.Esm.Conversion.Schema;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Quest;
using BethesdaMultitool.Core.Formats.Esm.Parsing;
using Xunit;
using static BethesdaMultitool.Tests.Helpers.EsmTestRecordBuilder;

namespace BethesdaMultitool.Tests.Core.Formats.Esm.Parsing;

/// <summary>
///     Fallout 3's master stores an INFO's response data (TRDT) at three lengths: 24 bytes, 20 bytes (it ends after
///     the sound) and 16 bytes (it ends after the response number). The plugin parser read only the 24-byte form, so a
///     response under a short one kept number 0 and its voice file, named by the stored number, bound to nothing
///     (5,142 files of Fallout3.esm in the voice catalog of December 7, 2026). Synthetic records only; each test names
///     the near miss it fails on.
/// </summary>
public sealed class ShortResponseDataTests
{
    private const uint InfoFormId = 0x000198CD;
    private const uint Sound = 0x00154A20;

    /// <summary>
    ///     A 16-byte TRDT gives its response its number, emotion and value, and no sound. Near miss: the old length
    ///     gate, which left number 0 and emotion 0.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_16_byte_form_keeps_its_response_number(bool bigEndian)
    {
        var response = Assert.Single(Parse(bigEndian, ("TRDT", ResponseData(16, bigEndian, 3)),
            ("NAM1", NullTermString("Grrarrr!"))).Responses);

        Assert.Equal<byte>(3, response.ResponseNumber);
        Assert.Equal(2u, response.EmotionType);
        Assert.Equal(50, response.EmotionValue);
        Assert.Null(response.SoundFormId);
        Assert.Equal("Grrarrr!", response.Text);
    }

    /// <summary>A 20-byte TRDT holds the sound too. Near miss: reading it as the 16-byte form.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_20_byte_form_keeps_its_number_and_its_sound(bool bigEndian)
    {
        var response = Assert.Single(Parse(bigEndian, ("TRDT", ResponseData(20, bigEndian, 2)),
            ("NAM1", NullTermString("What's on your mind?"))).Responses);

        Assert.Equal<byte>(2, response.ResponseNumber);
        Assert.Equal(Sound, response.SoundFormId);
    }

    /// <summary>
    ///     Short and whole forms in one INFO: each response takes the number of its own TRDT, in stored order. Near
    ///     miss: a skipped short TRDT, which would also leave its response the idle of the one before.
    /// </summary>
    [Fact]
    public void Mixed_lengths_number_each_response_from_its_own_data()
    {
        var info = Parse(false,
            ("TRDT", ResponseData(24, false, 1)), ("NAM1", NullTermString("One.")),
            ("TRDT", ResponseData(16, false, 2)), ("NAM1", NullTermString("Two.")),
            ("TRDT", ResponseData(20, false, 3)), ("NAM1", NullTermString("Three.")));

        Assert.Equal(new byte[] { 1, 2, 3 }, info.Responses.Select(response => response.ResponseNumber).ToArray());
        Assert.Equal(new uint?[] { Sound, null, Sound }, info.Responses.Select(response => response.SoundFormId).ToArray());
    }

    /// <summary>
    ///     A TRDT of no known length is still left unread: 12 bytes end before the number. Near miss: a gate that takes
    ///     any length and reads past the data.
    /// </summary>
    [Fact]
    public void A_form_too_short_for_the_number_is_not_read()
    {
        var response = Assert.Single(Parse(false, ("TRDT", ResponseData(24, false, 4)[..12]),
            ("NAM1", NullTermString("Cut."))).Responses);

        Assert.Equal<byte>(0, response.ResponseNumber);
        Assert.Equal(0u, response.EmotionType);
    }

    /// <summary>The registry holds exactly the three lengths, the short ones as prefixes of the whole one.</summary>
    [Fact]
    public void The_schema_registry_knows_the_three_lengths_and_no_other()
    {
        Assert.NotNull(SubrecordSchemaRegistry.GetSchema("TRDT", "INFO", 24));
        Assert.NotNull(SubrecordSchemaRegistry.GetSchema("TRDT", "INFO", 20));
        Assert.NotNull(SubrecordSchemaRegistry.GetSchema("TRDT", "INFO", 16));
        Assert.Null(SubrecordSchemaRegistry.GetSchema("TRDT", "INFO", 12));
        Assert.Null(SubrecordSchemaRegistry.GetSchema("TRDT", "INFO", 28));
    }

    /// <summary>The first <paramref name="length" /> bytes of a 24-byte TRDT: Happy 50, the number, the sound, a flag.</summary>
    private static byte[] ResponseData(int length, bool bigEndian, byte number)
    {
        var data = new byte[24];
        Write(data.AsSpan(0), 2, bigEndian);
        Write(data.AsSpan(4), 50, bigEndian);
        data[12] = number;
        Write(data.AsSpan(16), Sound, bigEndian);
        data[20] = 1;
        return data[..length];
    }

    private static void Write(Span<byte> target, uint value, bool bigEndian)
    {
        if (bigEndian)
        {
            BinaryPrimitives.WriteUInt32BigEndian(target, value);
        }
        else
        {
            BinaryPrimitives.WriteUInt32LittleEndian(target, value);
        }
    }

    /// <summary>Runs the plugin parser over one INFO built from the given subrecords.</summary>
    private static DialogueRecord Parse(bool bigEndian, params (string Signature, byte[] Data)[] subrecords)
    {
        var bytes = BuildRecordBytes(InfoFormId, "INFO", bigEndian, subrecords);
        var scanResult = MakeScanResult([MakeRecord("INFO", InfoFormId, 0, (uint)(bytes.Length - 24), bigEndian)]);

        using var mapped = MemoryMappedFile.CreateNew(null, bytes.Length);
        using var accessor = mapped.CreateViewAccessor(0, bytes.Length);
        accessor.WriteArray(0, bytes, 0, bytes.Length);

        var parser = new RecordParser(scanResult, new Dictionary<uint, string>(), accessor, bytes.Length);
        return Assert.Single(parser.ParseDialogue());
    }
}
