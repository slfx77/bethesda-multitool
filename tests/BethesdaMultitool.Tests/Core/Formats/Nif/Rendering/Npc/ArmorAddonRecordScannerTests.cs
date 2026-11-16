using System.Buffers.Binary;
using System.Text;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Appearance.Scanning;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Npc;

public sealed class ArmorAddonRecordScannerTests
{
    [Fact]
    public void Process_ReadsBipedFlagsFromBmdt_NotData()
    {
        var bmdt = new byte[8];
        bmdt[0] = 0x10;

        var data = new byte[12];
        data[0] = 0x78;
        data[1] = 0x56;
        data[2] = 0x34;
        data[3] = 0x12;

        var (recordBytes, record) = EsmTestRecordBuilder.BuildAnalyzerRecord(
            0x00044947,
            "ARMA",
            false,
            ("EDID", EsmTestRecordBuilder.NullTermString("ARMAPowerfist")),
            ("BMDT", bmdt),
            ("MODL", EsmTestRecordBuilder.NullTermString(@"weapons\hand2hand\powerfist.nif")),
            ("DATA", data));

        var scanEntry = ArmorAddonRecordScanner.Process(recordBytes, false, record);

        Assert.NotNull(scanEntry);
        Assert.Equal(0x10u, scanEntry.BipedFlags);
        Assert.Equal(@"weapons\hand2hand\powerfist.nif", scanEntry.MaleModelPath);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Process_RetainsSeparateCompleteMaleAndFemaleAlternates(bool bigEndian)
    {
        var flags = new byte[8];
        if (bigEndian) BinaryPrimitives.WriteUInt32BigEndian(flags, 4);
        else BinaryPrimitives.WriteUInt32LittleEndian(flags, 4);
        var (bytes, record) = EsmTestRecordBuilder.BuildAnalyzerRecord(0x100, "ARMA", bigEndian,
            ("BOD2", flags), ("MOD2", EsmTestRecordBuilder.NullTermString("male.nif")),
            ("MOD3", EsmTestRecordBuilder.NullTermString("female.nif")),
            ("MO2S", Alternates(bigEndian, ("MaleShape", 0x01000200u, 7), ("HiddenShape", 0u, 2))),
            ("MO3S", Alternates(bigEndian, ("FemaleShape", 0x01000300u, -1))));

        var addon = ArmorAddonRecordScanner.Process(bytes, bigEndian, record, BethesdaGame.Skyrim);

        Assert.NotNull(addon);
        Assert.Equal(new AlternateTextureEntry[]
        {
            new("MaleShape", 0x01000200u, 7), new("HiddenShape", 0u, 2)
        }, addon.MaleAlternateTextures);
        Assert.Equal(new AlternateTextureEntry("FemaleShape", 0x01000300u, -1), Assert.Single(addon.FemaleAlternateTextures));
        Assert.Empty(addon.MaleAlternateTextureIssues);
        Assert.Empty(addon.FemaleAlternateTextureIssues);
    }

    [Theory]
    [InlineData("MO2S", "truncated")]
    [InlineData("MO2S", "duplicate")]
    [InlineData("MO2S", "trailing")]
    [InlineData("MO3S", "truncated")]
    [InlineData("MO3S", "duplicate")]
    [InlineData("MO3S", "trailing")]
    public void Process_ReportsInvalidAlternatesWithoutLosingTheOtherSex(string signature, string failure)
    {
        var valid = Alternates(false, ("First", 0x100u, 0), ("Second", 0x200u, 1));
        var fields = new List<(string, byte[])>
        {
            ("BOD2", new byte[] { 4, 0, 0, 0, 0, 0, 0, 0 }),
            ("MOD2", EsmTestRecordBuilder.NullTermString("male.nif")),
            ("MOD3", EsmTestRecordBuilder.NullTermString("female.nif")),
            (signature == "MO2S" ? "MO3S" : "MO2S", valid),
            (signature, failure == "truncated" ? valid[..^1] : failure == "trailing" ? [.. valid, 0] : valid)
        };
        if (failure == "duplicate") fields.Add((signature, valid));
        var (bytes, record) = EsmTestRecordBuilder.BuildAnalyzerRecord(0x100, "ARMA", false, fields.ToArray());

        var addon = ArmorAddonRecordScanner.Process(bytes, false, record, BethesdaGame.Skyrim);

        Assert.NotNull(addon);
        Assert.Empty(signature == "MO2S" ? addon.MaleAlternateTextures : addon.FemaleAlternateTextures);
        Assert.Contains(signature, Assert.Single(signature == "MO2S" ? addon.MaleAlternateTextureIssues : addon.FemaleAlternateTextureIssues));
        Assert.Equal(2, (signature == "MO2S" ? addon.FemaleAlternateTextures : addon.MaleAlternateTextures).Count);
        Assert.Empty(signature == "MO2S" ? addon.FemaleAlternateTextureIssues : addon.MaleAlternateTextureIssues);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Process_RefusesAlternatesWhenOuterSubrecordFramingIsIncomplete(bool hasValidPrefix)
    {
        var payload = Alternates(false, ("Shape", 0x100u, 0));
        var fields = new List<(string, byte[])>
        {
            ("BOD2", new byte[] { 4, 0, 0, 0, 0, 0, 0, 0 }),
            ("MOD2", EsmTestRecordBuilder.NullTermString("male.nif")),
            ("MOD3", EsmTestRecordBuilder.NullTermString("female.nif")),
            ("DNAM", new byte[12]),
            ("MO3S", payload)
        };
        if (hasValidPrefix) fields.Add(("MO2S", payload));
        fields.Add(("MO2S", payload));
        var (bytes, record) = EsmTestRecordBuilder.BuildAnalyzerRecord(0x100, "ARMA", false, fields.ToArray());
        // Keep the main record's extent intact, but make the final subrecord claim one unavailable byte.
        // The tolerant subrecord parser omits that entire occurrence, concealing either presence or duplication.
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(bytes.Length - payload.Length - 2),
            checked((ushort)(payload.Length + 1)));

        var addon = ArmorAddonRecordScanner.Process(bytes, false, record, BethesdaGame.Skyrim);

        Assert.NotNull(addon);
        Assert.Equal("male.nif", addon.MaleModelPath);
        Assert.Empty(addon.MaleAlternateTextures);
        Assert.Empty(addon.FemaleAlternateTextures);
        Assert.NotEmpty(addon.MaleAlternateTextureIssues);
        Assert.NotEmpty(addon.FemaleAlternateTextureIssues);
    }

    /// <summary>
    ///     Fallout 3 and New Vegas: the female biped model is MOD3 with its MO3S list, the male one MODL with its MODS
    ///     list; MOD2 is the male world model (the "GO" ground object) and is never read as the female model. Fails
    ///     at HEAD by design: today's MOD2 read makes FemaleModelPath "maleGO.nif" and reads no Fallout list.
    /// </summary>
    [Theory]
    [InlineData(BethesdaGame.Fallout3)]
    [InlineData(BethesdaGame.FalloutNewVegas)]
    internal void Process_FalloutAddon_FemaleModelIsMod3WithItsMo3sList(BethesdaGame game)
    {
        var bmdt = new byte[8];
        BinaryPrimitives.WriteUInt32LittleEndian(bmdt, 0x10);
        var (bytes, record) = EsmTestRecordBuilder.BuildAnalyzerRecord(0x200, "ARMA", false,
            ("BMDT", bmdt),
            ("MODL", EsmTestRecordBuilder.NullTermString("male.nif")),
            ("MODS", Alternates(false, ("PARightHand", 0x200u, 0))),
            ("MOD2", EsmTestRecordBuilder.NullTermString("maleGO.nif")),
            ("MOD3", EsmTestRecordBuilder.NullTermString("female.nif")),
            ("MO3S", Alternates(false, ("rightglove", 0x201u, 0))));

        var addon = ArmorAddonRecordScanner.Process(bytes, false, record, game);

        Assert.NotNull(addon);
        Assert.Equal("male.nif", addon.MaleModelPath);
        Assert.Equal("female.nif", addon.FemaleModelPath);
        Assert.Equal(new AlternateTextureEntry("PARightHand", 0x200u, 0), Assert.Single(addon.MaleAlternateTextures));
        Assert.Equal(new AlternateTextureEntry("rightglove", 0x201u, 0), Assert.Single(addon.FemaleAlternateTextures));
        Assert.Empty(addon.MaleAlternateTextureIssues);
        Assert.Empty(addon.FemaleAlternateTextureIssues);
    }

    /// <summary>Builds count-in-record-order payloads with literal little-endian entry fields.</summary>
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
