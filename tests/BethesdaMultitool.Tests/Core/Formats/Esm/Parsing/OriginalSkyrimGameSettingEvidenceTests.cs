using System.Buffers.Binary;
using System.Text;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Formats.Esm.Parsing;
using BethesdaMultitool.Core.Formats.Esm.Records;
using BethesdaMultitool.Core.Formats.Esm.Runtime;
using BethesdaMultitool.Core.Formats.Nif.Rendering.NpcAssembly;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Semantic.LoadOrder;
using Xunit;
using static BethesdaMultitool.Tests.Helpers.EsmTestRecordBuilder;

namespace BethesdaMultitool.Tests.Core.Formats.Esm.Parsing;

/// <summary>Original GMST bytes must establish a unique float field before they can supply an actor pose multiplier.</summary>
public sealed class OriginalSkyrimGameSettingEvidenceTests
{
    private const uint FormId = 0x800;
    private const string Target = "fBodyMorphWeaponAdjustMult";

    /// <summary>Independent IEEE-754 bytes establish both source endiannesses without changing record identity.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void OriginalFloatFieldResolvesWithSourceIdentity(bool bigEndian)
    {
        var bytes = BuildRecordBytes(FormId, "GMST", bigEndian,
            ("EDID", NullTermString(Target)), ("DATA", FloatBytes(bigEndian)));
        var (record, scan) = Parse(bytes, bigEndian);
        var result = Resolve(record, scan);

        Assert.Equal(0x3E4CCCCDu, BitConverter.SingleToUInt32Bits(result.Value!.Value));
        Assert.False(result.UsesNativeDefault);
        Assert.Same(record, result.Winner!.Record);
        Assert.Equal(FormId, record.FormId);
        Assert.Equal(bigEndian, record.IsBigEndian);
        Assert.True(record.RawEvidence!.HasExactFloatData);
        Assert.Equal(new[] { Target }, record.RawEvidence.EditorIds);
        Assert.Empty(record.RawEvidence.Diagnostics);
    }

    /// <summary>A discarded malformed duplicate must not make the preceding complete DATA look like a valid winner.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TruncatedDuplicateDataRefusesTheParsedPrefix(bool bigEndian)
    {
        var bytes = BuildRecordBytes(FormId, "GMST", bigEndian,
            ("EDID", NullTermString(Target)), ("DATA", FloatBytes(bigEndian)), ("DATA", new byte[3]));
        WriteLength(bytes.AsSpan(bytes.Length - 5), 4, bigEndian);
        var (record, scan) = Parse(bytes, bigEndian);

        Assert.Equal(0.2f, record.FloatValue); // Existing display parsing deliberately remains permissive.
        Assert.False(record.RawEvidence!.IsFramingComplete);
        Assert.False(record.RawEvidence.HasExactFloatData);
        AssertUnavailable(Resolve(record, scan));
    }

    /// <summary>Every authored EDID survives last-field parsing, including a target overwritten by an unrelated name.</summary>
    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void DuplicateEditorIdsCannotHideTheTarget(bool bigEndian, bool targetLast)
    {
        var first = targetLast ? "fUnrelated" : Target;
        var last = targetLast ? Target : "fUnrelated";
        var bytes = BuildRecordBytes(FormId, "GMST", bigEndian,
            ("EDID", NullTermString(first)), ("EDID", NullTermString(last)), ("DATA", FloatBytes(bigEndian)));
        var (record, scan) = Parse(bytes, bigEndian);

        Assert.Equal(last, record.EditorId);
        Assert.Equal(new[] { first, last }, record.RawEvidence!.EditorIds);
        Assert.True(record.RawEvidence.HasCompleteEditorIds);
        Assert.False(record.RawEvidence.HasUnambiguousEditorId);
        var result = Resolve(record, scan);
        AssertUnavailable(result);
        Assert.Same(record, Assert.Single(result.Candidates).Record);
    }

    /// <summary>Equal and conflicting DATA duplicates remain ambiguous instead of choosing the last float.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void DuplicateDataDoesNotAcquireAUniqueFloat(bool conflicting)
    {
        var last = conflicting ? Convert.FromHexString("0000403f") : FloatBytes(false);
        var bytes = BuildRecordBytes(FormId, "GMST", false,
            ("EDID", NullTermString(Target)), ("DATA", FloatBytes(false)), ("DATA", last));
        var (record, scan) = Parse(bytes);

        Assert.Equal(conflicting ? 0.75f : 0.2f, record.FloatValue);
        Assert.True(record.RawEvidence!.IsFramingComplete);
        Assert.False(record.RawEvidence.HasExactFloatData);
        AssertUnavailable(Resolve(record, scan));
    }

    /// <summary>Neither missing float bytes nor an oversized field is admitted by the new source-proof consumer.</summary>
    [Theory]
    [InlineData(0)]
    [InlineData(3)]
    [InlineData(5)]
    public void NumericDataMustHaveTheExactExtent(int length)
    {
        var data = new byte[length];
        FloatBytes(false).AsSpan(0, Math.Min(4, length)).CopyTo(data);
        var (record, scan) = Parse(BuildRecordBytes(FormId, "GMST", false,
            ("EDID", NullTermString(Target)), ("DATA", data)));

        Assert.True(record.RawEvidence!.IsFramingComplete);
        Assert.False(record.RawEvidence.HasExactFloatData);
        AssertUnavailable(Resolve(record, scan));
    }

    /// <summary>Unproved identities cannot establish target absence even if permissive display parsing chooses another name.</summary>
    [Theory]
    [InlineData("unterminated")]
    [InlineData("control")]
    [InlineData("embedded-null")]
    public void MalformedUnrelatedIdentityCannotProveDefault(string kind)
    {
        var identity = kind switch
        {
            "unterminated" => Encoding.ASCII.GetBytes("fUnrelated"),
            "control" => NullTermString("fUnrelated\u0001"),
            _ => Encoding.ASCII.GetBytes("fUnrelated\0" + Target + "\0")
        };
        var (record, scan) = Parse(BuildRecordBytes(FormId, "GMST", false,
            ("EDID", identity), ("DATA", FloatBytes(false))));

        Assert.True(record.RawEvidence!.IsFramingComplete);
        Assert.False(record.RawEvidence.HasCompleteEditorIds);
        AssertUnavailable(Resolve(record, scan));
    }

    /// <summary>Malformed markers and short trailing headers cannot hide later fields behind a complete first float.</summary>
    [Theory]
    [InlineData("dangling-extended")]
    [InlineData("repeated-extended")]
    [InlineData("short-extended")]
    [InlineData("short-header")]
    public void IncompleteFramingRefusesTheNumericPrefix(string kind)
    {
        var fields = new List<(string, byte[])>
        {
            ("EDID", NullTermString(Target)), ("DATA", FloatBytes(false))
        };
        fields.Add(("XXXX", kind == "short-extended" ? new byte[3] : new byte[] { 4, 0, 0, 0 }));
        if (kind == "repeated-extended") fields.Add(("XXXX", new byte[] { 4, 0, 0, 0 }));
        var bytes = BuildRecordBytes(FormId, "GMST", false, fields.ToArray());
        if (kind == "short-header")
        {
            bytes = bytes[..^5];
            BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(4), (uint)(bytes.Length - 24));
        }
        var (record, scan) = Parse(bytes);

        Assert.Equal(0.2f, record.FloatValue);
        Assert.False(record.RawEvidence!.IsFramingComplete);
        AssertUnavailable(Resolve(record, scan));
    }

    /// <summary>A valid paired extended-size field is admitted without confusing the following zero-length header.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void CompleteExtendedNumericFieldIsSupported(bool bigEndian)
    {
        var extent = bigEndian ? new byte[] { 0, 0, 0, 4 } : new byte[] { 4, 0, 0, 0 };
        var bytes = BuildRecordBytes(FormId, "GMST", bigEndian,
            ("EDID", NullTermString(Target)), ("XXXX", extent), ("DATA", FloatBytes(bigEndian)));
        WriteLength(bytes.AsSpan(bytes.Length - 6), 0, bigEndian);
        var (record, scan) = Parse(bytes, bigEndian);

        Assert.True(record.RawEvidence!.HasExactFloatData);
        Assert.Empty(record.RawEvidence.Diagnostics);
        Assert.Equal(0.2f, Resolve(record, scan).Value);
    }

    /// <summary>A complete unrelated string setting does not need float layout to establish genuine target absence.</summary>
    [Fact]
    public void CompleteUnrelatedStringAllowsTheNativeDefault()
    {
        var (record, scan) = Parse(BuildRecordBytes(FormId, "GMST", false,
            ("EDID", NullTermString("sUnrelated")), ("DATA", NullTermString("Long string value"))));

        Assert.True(record.RawEvidence!.HasUnambiguousEditorId);
        Assert.False(record.RawEvidence.HasExactFloatData);
        var result = Resolve(record, scan);
        Assert.Equal(0.5f, result.Value);
        Assert.True(result.UsesNativeDefault);
        Assert.Empty(result.Candidates);
    }

    /// <summary>Other games preserve the existing typed last-field behavior without acquiring Skyrim raw admission.</summary>
    [Fact]
    public void FalloutParsingRemainsUnchanged()
    {
        var bytes = BuildRecordBytes(FormId, "GMST", false,
            ("EDID", NullTermString(Target)), ("DATA", FloatBytes(false)),
            ("DATA", Convert.FromHexString("0000403faa")));
        var (record, _) = Parse(bytes, game: BethesdaGame.FalloutNewVegas);

        Assert.Equal(0.75f, record.FloatValue);
        Assert.Null(record.RawEvidence);
    }

    /// <summary>Retained identity and numeric evidence own their values independently of the caller's input array.</summary>
    [Fact]
    public void SourceBufferReuseCannotRewriteEvidence()
    {
        var bytes = BuildRecordBytes(FormId, "GMST", false,
            ("EDID", NullTermString(Target)), ("DATA", FloatBytes(false)));
        var (record, scan) = Parse(bytes);
        Array.Fill(bytes, (byte)0xCC);

        Assert.Equal(Target, Assert.Single(record.RawEvidence!.EditorIds));
        Assert.True(record.RawEvidence.HasExactFloatData);
        Assert.Equal(0.2f, Resolve(record, scan).Value);
    }

    /// <summary>A named but valueless setting remains an unresolved override, never an absent native default.</summary>
    [Fact]
    public void MissingDataRetainsTheNamedOverride()
    {
        var (record, scan) = Parse(BuildRecordBytes(FormId, "GMST", false, ("EDID", NullTermString(Target))));

        Assert.True(record.RawEvidence!.HasUnambiguousEditorId);
        Assert.False(record.RawEvidence.HasExactFloatData);
        var result = Resolve(record, scan);
        AssertUnavailable(result);
        Assert.Same(record, Assert.Single(result.Candidates).Record);
    }

    /// <summary>Runs the existing record parser over exact source bytes and preserves its same-scan physical record evidence.</summary>
    private static (GameSettingRecord Record, EsmRecordScanResult Scan) Parse(byte[] bytes,
        bool bigEndian = false, BethesdaGame game = BethesdaGame.Skyrim)
    {
        var original = bytes.ToArray();
        var scan = new EsmRecordScanResult
        {
            Game = game,
            MainRecords = [new DetectedMainRecord("GMST", (uint)(bytes.Length - 24), 0, FormId, 0, bigEndian)]
        };
        var parser = new RecordParser(scan, null, new ByteArrayMemoryAccessor(bytes), bytes.Length, null);
        var record = Assert.Single(parser.ParseGameSettings());
        Assert.Equal(original, bytes);
        return (record, scan);
    }

    /// <summary>Uses actual parsed originals and physical headers rather than manufacturing a typed validity claim.</summary>
    private static OriginalSkyrimWeaponAdjustmentMultiplierResolution Resolve(GameSettingRecord record, EsmRecordScanResult scan)
    {
        var order = PluginLoadOrder.Create(["OriginalSkyrim.esp"], false, _ => []);
        var records = new RecordCollection { Game = BethesdaGame.Skyrim, GameSettings = [record] };
        var selection = LoadOrderSelectionView.FromParsedSources(order, [(order.Entries[0], records, scan)]);
        Assert.True(selection.HasCompleteGameSettingSources);
        return OriginalSkyrimWeaponAdjustmentMultiplierResolver.Resolve(selection);
    }

    /// <summary>Requires an explicit unresolved result without an earlier or native fallback.</summary>
    private static void AssertUnavailable(OriginalSkyrimWeaponAdjustmentMultiplierResolution result)
    {
        Assert.Null(result.Value);
        Assert.False(result.UsesNativeDefault);
        Assert.Null(result.Winner);
    }

    /// <summary>Provides literal IEEE-754 bytes for 0.2 in either source byte order.</summary>
    private static byte[] FloatBytes(bool bigEndian) => Convert.FromHexString(bigEndian ? "3e4ccccd" : "cdcc4c3e");

    /// <summary>Changes a deliberately authored subrecord length without repairing its payload.</summary>
    private static void WriteLength(Span<byte> target, ushort length, bool bigEndian)
    {
        if (bigEndian) BinaryPrimitives.WriteUInt16BigEndian(target, length);
        else BinaryPrimitives.WriteUInt16LittleEndian(target, length);
    }
}
