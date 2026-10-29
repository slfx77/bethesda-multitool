using System.Buffers.Binary;
using System.Text;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Appearance.Scanning;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Npc;

public sealed class OriginalSkyrimAmmoRecordScannerTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Process_RetainsModelAndOrderedTextureReferencesWithoutBorrowingBytes(bool bigEndian)
    {
        var (bytes, record) = EsmTestRecordBuilder.BuildAnalyzerRecord(0x0101397F, "AMMO", bigEndian,
            ("EDID", EsmTestRecordBuilder.NullTermString("FixtureArrow")),
            ("MODL", EsmTestRecordBuilder.NullTermString(@"Weapons\Steel\SteelArrow.nif")),
            ("MODS", Alternates(bigEndian, ("First", 0x11223344u, 7), ("Zero", 0u, -1), ("Null", 0x28u, 2))),
            ("DATA", Enumerable.Repeat((byte)0xFF, 16).ToArray()));

        var ammo = OriginalSkyrimAmmoRecordScanner.Process(bytes, bigEndian, record);
        Array.Clear(bytes);

        Assert.Equal(0x0101397Fu, ammo.FormId);
        Assert.Equal("FixtureArrow", ammo.EditorId);
        Assert.Equal(@"Weapons\Steel\SteelArrow.nif", ammo.ModelPath);
        Assert.Equal(new AlternateTextureEntry[]
        {
            new("First", 0x11223344u, 7), new("Zero", 0u, -1), new("Null", 0x28u, 2)
        }, ammo.AlternateTextures);
        Assert.Empty(ammo.PreparationIssues);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Process_AdmitsAbsentOrExplicitlyEmptyAlternateList(bool hasEmptyList)
    {
        var fields = new List<(string, byte[])>
        {
            ("MODL", EsmTestRecordBuilder.NullTermString("arrow.nif"))
        };
        if (hasEmptyList) fields.Add(("MODS", new byte[4]));
        var (bytes, record) = EsmTestRecordBuilder.BuildAnalyzerRecord(1, "AMMO", false, fields.ToArray());

        var ammo = OriginalSkyrimAmmoRecordScanner.Process(bytes, false, record);

        Assert.Equal("arrow.nif", ammo.ModelPath);
        Assert.Empty(ammo.AlternateTextures);
        Assert.Empty(ammo.PreparationIssues);
    }

    [Theory]
    [InlineData("truncated")]
    [InlineData("trailing")]
    [InlineData("count")]
    [InlineData("empty-name")]
    [InlineData("duplicate")]
    [InlineData("missing-count")]
    public void Process_RefusesMalformedOrDuplicateAlternatesWithoutAdmittingAPrefix(string failure)
    {
        var valid = Alternates(false, ("First", 0x100u, 0), ("Second", 0x200u, 1));
        var payload = failure switch
        {
            "truncated" => valid[..^1],
            "trailing" => [.. valid, (byte)0],
            "empty-name" => Alternates(false, ("", 0x100u, 0)),
            "missing-count" => Array.Empty<byte>(),
            _ => valid.ToArray()
        };
        if (failure == "count") BinaryPrimitives.WriteUInt32LittleEndian(payload, 3);
        var fields = new List<(string, byte[])>
        {
            ("MODL", EsmTestRecordBuilder.NullTermString("arrow.nif")), ("MODS", payload)
        };
        if (failure == "duplicate") fields.Add(("MODS", valid));
        var (bytes, record) = EsmTestRecordBuilder.BuildAnalyzerRecord(1, "AMMO", false, fields.ToArray());

        var ammo = OriginalSkyrimAmmoRecordScanner.Process(bytes, false, record);

        Assert.Equal("arrow.nif", ammo.ModelPath);
        Assert.Empty(ammo.AlternateTextures);
        Assert.Contains("MODS", Assert.Single(ammo.PreparationIssues));
    }

    [Theory]
    [InlineData("absent")]
    [InlineData("empty")]
    [InlineData("duplicate")]
    public void Process_RetainsIdentityButRefusesAnAmbiguousOrMissingModel(string failure)
    {
        var fields = new List<(string, byte[])> { ("EDID", EsmTestRecordBuilder.NullTermString("UnusableAmmo")) };
        if (failure != "absent")
            fields.Add(("MODL", EsmTestRecordBuilder.NullTermString(failure == "empty" ? "" : "first.nif")));
        if (failure == "duplicate") fields.Add(("MODL", EsmTestRecordBuilder.NullTermString("second.nif")));
        var (bytes, record) = EsmTestRecordBuilder.BuildAnalyzerRecord(0x123, "AMMO", false, fields.ToArray());

        var ammo = OriginalSkyrimAmmoRecordScanner.Process(bytes, false, record);

        Assert.Equal(0x123u, ammo.FormId);
        Assert.Equal("UnusableAmmo", ammo.EditorId);
        Assert.Null(ammo.ModelPath);
        Assert.Contains("MODL", Assert.Single(ammo.PreparationIssues));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Process_RefusesOuterFramingTruncationEvenWhenAValidListPrecedesIt(bool hasValidPrefix)
    {
        var payload = Alternates(false, ("First", 0x100u, 0));
        var fields = new List<(string, byte[])> { ("MODL", EsmTestRecordBuilder.NullTermString("arrow.nif")) };
        if (hasValidPrefix) fields.Add(("MODS", payload));
        fields.Add(("MODS", payload));
        var (bytes, record) = EsmTestRecordBuilder.BuildAnalyzerRecord(1, "AMMO", false, fields.ToArray());
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(bytes.Length - payload.Length - 2),
            checked((ushort)(payload.Length + 1)));

        var ammo = OriginalSkyrimAmmoRecordScanner.Process(bytes, false, record);

        Assert.Null(ammo.ModelPath);
        Assert.Empty(ammo.AlternateTextures);
        Assert.Contains("framing", Assert.Single(ammo.PreparationIssues));
    }

    [Fact]
    public void Process_RejectsUnframedTrailingBytes()
    {
        var (bytes, record) = EsmTestRecordBuilder.BuildAnalyzerRecord(1, "AMMO", false,
            ("MODL", EsmTestRecordBuilder.NullTermString("arrow.nif")));
        bytes = [.. bytes, 0];
        record = record with { DataSize = record.DataSize + 1, TotalSize = record.TotalSize + 1 };

        var ammo = OriginalSkyrimAmmoRecordScanner.Process(bytes, false, record);

        Assert.Null(ammo.ModelPath);
        Assert.Contains("framing", Assert.Single(ammo.PreparationIssues));
    }

    [Fact]
    public void Process_RetainsKnownAmmoIdentityWhenItsPayloadIsUnavailable()
    {
        var (bytes, record) = EsmTestRecordBuilder.BuildAnalyzerRecord(0x123, "AMMO", false,
            ("MODL", EsmTestRecordBuilder.NullTermString("arrow.nif")));

        var ammo = OriginalSkyrimAmmoRecordScanner.Process(bytes[..^1], false, record);

        Assert.Equal(0x123u, ammo.FormId);
        Assert.Null(ammo.ModelPath);
        Assert.Contains("unavailable", Assert.Single(ammo.PreparationIssues));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Process_ConsumesTheCompleteExtendedSizeAlternatePayload(bool bigEndian)
    {
        var payload = Alternates(bigEndian, ("Extended", 0x11223344u, 9));
        var size = new byte[4];
        if (bigEndian) BinaryPrimitives.WriteUInt32BigEndian(size, (uint)payload.Length);
        else BinaryPrimitives.WriteUInt32LittleEndian(size, (uint)payload.Length);
        var (bytes, record) = EsmTestRecordBuilder.BuildAnalyzerRecord(1, "AMMO", bigEndian,
            ("MODL", EsmTestRecordBuilder.NullTermString("arrow.nif")), ("XXXX", size), ("MODS", payload));

        var ammo = OriginalSkyrimAmmoRecordScanner.Process(bytes, bigEndian, record);

        Assert.Equal(new AlternateTextureEntry("Extended", 0x11223344u, 9), Assert.Single(ammo.AlternateTextures));
        Assert.Empty(ammo.PreparationIssues);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ProcessQuiverSetting_RetainsAnExplicitQualifiedLimit(bool bigEndian)
    {
        var value = new byte[4];
        if (bigEndian) BinaryPrimitives.WriteInt32BigEndian(value, 20);
        else BinaryPrimitives.WriteInt32LittleEndian(value, 20);
        var (bytes, record) = EsmTestRecordBuilder.BuildAnalyzerRecord(0x01000100, "GMST", bigEndian,
            ("EDID", EsmTestRecordBuilder.NullTermString("iMaxArrowsInQuiver")), ("DATA", value));

        var setting = OriginalSkyrimAmmoRecordScanner.ProcessQuiverSetting(bytes, bigEndian, record);

        Assert.NotNull(setting);
        Assert.Equal(0x01000100u, setting.FormId);
        Assert.Equal("iMaxArrowsInQuiver", setting.EditorId);
        Assert.Equal(20, setting.MaximumArrows);
        Assert.Empty(setting.PreparationIssues);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(0)]
    [InlineData(19)]
    [InlineData(21)]
    public void ProcessQuiverSetting_RetainsButDoesNotAdmitUnqualifiedLimits(int value)
    {
        var data = new byte[4];
        BinaryPrimitives.WriteInt32LittleEndian(data, value);
        var (bytes, record) = EsmTestRecordBuilder.BuildAnalyzerRecord(0x100, "GMST", false,
            ("EDID", EsmTestRecordBuilder.NullTermString("iMaxArrowsInQuiver")), ("DATA", data));

        var setting = OriginalSkyrimAmmoRecordScanner.ProcessQuiverSetting(bytes, false, record);

        Assert.NotNull(setting);
        Assert.Equal(value, setting.MaximumArrows);
        Assert.Contains("outside", Assert.Single(setting.PreparationIssues));
    }

    [Theory]
    [InlineData("missing-data")]
    [InlineData("truncated-data")]
    [InlineData("duplicate-data")]
    [InlineData("duplicate-edid")]
    [InlineData("empty-edid")]
    [InlineData("trailing-name")]
    [InlineData("missing-edid")]
    [InlineData("partial-framing")]
    public void ProcessQuiverSetting_NeverTreatsMalformedOverrideAsAbsent(string failure)
    {
        var value = new byte[] { 20, 0, 0, 0 };
        var name = EsmTestRecordBuilder.NullTermString("iMaxArrowsInQuiver");
        var fields = new List<(string, byte[])>();
        if (failure != "missing-edid")
            fields.Add(("EDID", failure == "empty-edid" ? new byte[] { 0 } : failure == "trailing-name" ? [.. name, (byte)1] : name));
        if (failure == "duplicate-edid") fields.Add(("EDID", name));
        if (failure != "missing-data") fields.Add(("DATA", failure == "truncated-data" ? value[..^1] : value));
        if (failure == "duplicate-data") fields.Add(("DATA", value));
        var (bytes, record) = EsmTestRecordBuilder.BuildAnalyzerRecord(0x100, "GMST", false, fields.ToArray());
        if (failure == "partial-framing")
            BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(bytes.Length - value.Length - 2), 5);

        var setting = OriginalSkyrimAmmoRecordScanner.ProcessQuiverSetting(bytes, false, record);

        Assert.NotNull(setting);
        Assert.Equal(0x100u, setting.FormId);
        Assert.NotEmpty(setting.PreparationIssues);
    }

    [Fact]
    public void ProcessQuiverSetting_IgnoresACompleteUnrelatedSetting()
    {
        var (bytes, record) = EsmTestRecordBuilder.BuildAnalyzerRecord(0x100, "GMST", false,
            ("EDID", EsmTestRecordBuilder.NullTermString("fUnrelated")), ("DATA", new byte[] { 1 }));

        Assert.Null(OriginalSkyrimAmmoRecordScanner.ProcessQuiverSetting(bytes, false, record));
    }

    private static byte[] Alternates(bool bigEndian, params (string Name, uint Texture, int Index)[] entries)
    {
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream, Encoding.ASCII, leaveOpen: true);
        Span<byte> count = stackalloc byte[4];
        if (bigEndian) BinaryPrimitives.WriteUInt32BigEndian(count, (uint)entries.Length);
        else BinaryPrimitives.WriteUInt32LittleEndian(count, (uint)entries.Length);
        writer.Write(count);
        foreach (var entry in entries)
        {
            var name = Encoding.ASCII.GetBytes(entry.Name);
            writer.Write(name.Length);
            writer.Write(name);
            writer.Write(entry.Texture);
            writer.Write(entry.Index);
        }
        return stream.ToArray();
    }
}
