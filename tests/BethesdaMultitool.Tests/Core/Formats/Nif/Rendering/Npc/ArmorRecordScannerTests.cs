using System.Buffers.Binary;
using System.Text;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Appearance.Scanning;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Npc;

public sealed class ArmorRecordScannerTests
{
    /// <summary>The MODS list planted in the Fallout fixture: the male biped model's (MODL) list.</summary>
    private static readonly AlternateTextureEntry[] ExpectedMaleBipedList =
    [
        new("UpperBody", 0x00000101u, 5)
    ];

    /// <summary>The MO3S list planted in the Fallout fixture: the female biped model's (MOD3) list.</summary>
    private static readonly AlternateTextureEntry[] ExpectedFemaleBipedList =
    [
        new("Arms", 0x00000103u, 1),
        new("UpperBody", 0x00000103u, 4)
    ];

    /// <summary>
    ///     Fallout 3 and New Vegas read MODS with MODL and MO3S with MOD3, never the world model's MO2S or MO4S, and
    ///     an Xbox 360 record reads its count big-endian with every entry field little-endian.
    /// </summary>
    [Theory]
    [InlineData(BethesdaGame.Fallout3, false)]
    [InlineData(BethesdaGame.FalloutNewVegas, false)]
    [InlineData(BethesdaGame.FalloutNewVegas, true)]
    internal void Process_FalloutArmor_ReadsTheBipedListsOfBothSexesAndNoWorldList(BethesdaGame game, bool bigEndian)
    {
        var bmdt = new byte[8];
        if (bigEndian)
        {
            BinaryPrimitives.WriteUInt32BigEndian(bmdt, 4);
        }
        else
        {
            BinaryPrimitives.WriteUInt32LittleEndian(bmdt, 4);
        }

        var (recordBytes, record) = EsmTestRecordBuilder.BuildAnalyzerRecord(
            0x100,
            "ARMO",
            bigEndian,
            ("BMDT", bmdt),
            ("MODL", EsmTestRecordBuilder.NullTermString("m.nif")),
            ("MODS", Alternates(bigEndian, ("UpperBody", 0x00000101u, 5))),
            ("MOD2", EsmTestRecordBuilder.NullTermString("mw.nif")),
            ("MO2S", Alternates(bigEndian, ("World", 0x00000102u, 0))),
            ("MOD3", EsmTestRecordBuilder.NullTermString("f.nif")),
            ("MO3S", Alternates(bigEndian, ("Arms", 0x00000103u, 1), ("UpperBody", 0x00000103u, 4))),
            ("MOD4", EsmTestRecordBuilder.NullTermString("fw.nif")),
            ("MO4S", Alternates(bigEndian, ("World4", 0x00000104u, 0))));

        var scanEntry = ArmorRecordScanner.Process(recordBytes, bigEndian, record, game);

        Assert.NotNull(scanEntry);
        Assert.Equal(ExpectedMaleBipedList, scanEntry.MaleBipedAlternateTextures);
        Assert.Equal(ExpectedFemaleBipedList, scanEntry.FemaleBipedAlternateTextures);
        Assert.Empty(scanEntry.MaleBipedAlternateTextureIssues);
        Assert.Empty(scanEntry.FemaleBipedAlternateTextureIssues);
        Assert.Equal("m.nif", scanEntry.MaleBipedModelPath);
        Assert.Equal("f.nif", scanEntry.FemaleBipedModelPath);
    }

    /// <summary>
    ///     Oblivion and Skyrim read no Fallout biped list even when a valid MODS payload is planted: the rule is
    ///     Fallout 3 and New Vegas only, never a family-wide read.
    /// </summary>
    [Theory]
    [InlineData(BethesdaGame.Oblivion)]
    [InlineData(BethesdaGame.Skyrim)]
    internal void Process_NonFalloutArmorWithModsBytes_ReadsNoFalloutList(BethesdaGame game)
    {
        var mods = Alternates(false, ("UpperBody", 0x00000101u, 0));
        var (recordBytes, record) = game == BethesdaGame.Oblivion
            ? EsmTestRecordBuilder.BuildAnalyzerRecord(
                0x100,
                "ARMO",
                false,
                ("BMDT", new byte[] { 0x04, 0x00, 0x00, 0x00 }),
                ("MODL", EsmTestRecordBuilder.NullTermString("m.nif")),
                ("MODS", mods))
            : EsmTestRecordBuilder.BuildAnalyzerRecord(
                0x100,
                "ARMO",
                false,
                ("BOD2", new byte[] { 0x04, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00 }),
                ("MODL", BitConverter.GetBytes(0x00000500u)),
                ("MODS", mods));

        var scanEntry = ArmorRecordScanner.Process(recordBytes, false, record, game);

        Assert.NotNull(scanEntry);
        Assert.Empty(scanEntry.MaleBipedAlternateTextures);
        Assert.Empty(scanEntry.FemaleBipedAlternateTextures);
        Assert.Empty(scanEntry.MaleBipedAlternateTextureIssues);
        Assert.Empty(scanEntry.FemaleBipedAlternateTextureIssues);
    }

    /// <summary>A duplicate or truncated list is an issue and an empty list; the other sex's list survives.</summary>
    [Theory]
    [InlineData("MODS", "duplicate")]
    [InlineData("MODS", "truncated")]
    [InlineData("MO3S", "duplicate")]
    [InlineData("MO3S", "truncated")]
    public void Process_FalloutArmor_DuplicateOrTruncatedListIsAnIssueAndKeepsTheOtherSex(
        string signature,
        string failure)
    {
        var valid = Alternates(false, ("First", 0x100u, 0), ("Second", 0x200u, 1));
        var fields = new List<(string, byte[])>
        {
            ("BMDT", new byte[] { 0x04, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00 }),
            ("MODL", EsmTestRecordBuilder.NullTermString("m.nif")),
            ("MOD3", EsmTestRecordBuilder.NullTermString("f.nif")),
            (signature == "MODS" ? "MO3S" : "MODS", valid),
            (signature, failure == "truncated" ? valid[..^1] : valid)
        };
        if (failure == "duplicate")
        {
            fields.Add((signature, valid));
        }

        var (recordBytes, record) = EsmTestRecordBuilder.BuildAnalyzerRecord(0x100, "ARMO", false, fields.ToArray());

        var scanEntry = ArmorRecordScanner.Process(recordBytes, false, record, BethesdaGame.FalloutNewVegas);

        Assert.NotNull(scanEntry);
        var male = signature == "MODS";
        Assert.Empty(male ? scanEntry.MaleBipedAlternateTextures : scanEntry.FemaleBipedAlternateTextures);
        Assert.Contains(signature, Assert.Single(
            male ? scanEntry.MaleBipedAlternateTextureIssues : scanEntry.FemaleBipedAlternateTextureIssues));
        Assert.Equal(2, (male ? scanEntry.FemaleBipedAlternateTextures : scanEntry.MaleBipedAlternateTextures).Count);
        Assert.Empty(male ? scanEntry.FemaleBipedAlternateTextureIssues : scanEntry.MaleBipedAlternateTextureIssues);
    }

    [Fact]
    public void Process_OblivionBmdt_SeparatesUInt16SlotsFromGeneralFlags()
    {
        // Mazoga's iron shield uses slot 0x2000 and Heavy (0x80). Interpreting TES4 BMDT
        // as Fallout's uint32 mask turns these bytes into the bogus slot value 0x00802000.
        byte[] bmdt = [0x00, 0x20, 0x80, 0x00];
        var (recordBytes, record) = EsmTestRecordBuilder.BuildAnalyzerRecord(
            0x00012344,
            "ARMO",
            false,
            ("EDID", EsmTestRecordBuilder.NullTermString("ArmorIronShield")),
            ("BMDT", bmdt),
            ("MODL", EsmTestRecordBuilder.NullTermString(@"Armor\Iron\Shield.NIF")));

        var scanEntry = ArmorRecordScanner.Process(
            recordBytes,
            false,
            record,
            BethesdaGame.Oblivion);

        Assert.NotNull(scanEntry);
        Assert.Equal(0x2000u, scanEntry.BipedFlags);
        Assert.Equal((byte)0x80, scanEntry.GeneralFlags);
    }

    [Fact]
    public void Process_ReadsBipedModelListFormId()
    {
        var bmdt = new byte[8];
        bmdt[0] = 0x04;

        var (recordBytes, record) = EsmTestRecordBuilder.BuildAnalyzerRecord(
            0x00012345,
            "ARMO",
            false,
            ("EDID", EsmTestRecordBuilder.NullTermString("ArmorBoomerWrist")),
            ("BMDT", bmdt),
            ("BIPL", BitConverter.GetBytes(0x00054321u)),
            ("MODL", EsmTestRecordBuilder.NullTermString(@"armor\boomeroutfit.nif")));

        var scanEntry = ArmorRecordScanner.Process(recordBytes, false, record);

        Assert.NotNull(scanEntry);
        Assert.Equal(0x04u, scanEntry.BipedFlags);
        Assert.Equal(0x00054321u, scanEntry.BipedModelListFormId);
    }

    [Fact]
    public void Process_OblivionArmor_ReadsBaseRatingAndRecordKind()
    {
        byte[] bmdt = [0x04, 0x00, 0x00, 0x00];
        byte[] data =
        [
            0x65, 0x04, 0xC8, 0x00, 0x00, 0x00, 0x00, 0x00,
            0x00, 0x00, 0x00, 0x00, 0x00, 0x00
        ];
        var (recordBytes, record) = EsmTestRecordBuilder.BuildAnalyzerRecord(
            0x0018AE4C,
            "ARMO",
            false,
            ("EDID", EsmTestRecordBuilder.NullTermString("ImperialPalaceCuirass")),
            ("BMDT", bmdt),
            ("MODL", EsmTestRecordBuilder.NullTermString(@"Armor\ImperialWatch\M\Cuirass.NIF")),
            ("DATA", data));

        var scanEntry = ArmorRecordScanner.Process(
            recordBytes,
            false,
            record,
            BethesdaGame.Oblivion);

        Assert.NotNull(scanEntry);
        Assert.False(scanEntry.IsClothing);
        Assert.Equal((ushort)1125, scanEntry.BaseArmorRating);
        Assert.Equal(200u, scanEntry.BaseValue);
    }

    [Fact]
    public void Process_OblivionClothing_PreservesKindWithoutTreatingDataAsArmorRating()
    {
        byte[] bmdt = [0x04, 0x00, 0x00, 0x00];
        byte[] data = [0x02, 0x00, 0x00, 0x00, 0x00, 0x00, 0x80, 0x3F];
        var (recordBytes, record) = EsmTestRecordBuilder.BuildAnalyzerRecord(
            0x000229AD,
            "CLOT",
            false,
            ("EDID", EsmTestRecordBuilder.NullTermString("MiddleShirt01")),
            ("BMDT", bmdt),
            ("MODL", EsmTestRecordBuilder.NullTermString(@"Clothes\MiddleClass\01\M\Shirt.NIF")),
            ("DATA", data));

        var scanEntry = ArmorRecordScanner.Process(
            recordBytes,
            false,
            record,
            BethesdaGame.Oblivion);

        Assert.NotNull(scanEntry);
        Assert.True(scanEntry.IsClothing);
        Assert.Equal((ushort)0, scanEntry.BaseArmorRating);
        Assert.Equal(2u, scanEntry.BaseValue);
    }

    [Fact]
    public void Process_OblivionBigEndianArmor_ReadsBaseRating()
    {
        byte[] bmdt = [0x00, 0x04, 0x00, 0x00];
        byte[] data =
        [
            0x04, 0x65, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00,
            0x00, 0x00, 0x00, 0x00, 0x00, 0x00
        ];
        var (recordBytes, record) = EsmTestRecordBuilder.BuildAnalyzerRecord(
            0x0018AE4C,
            "ARMO",
            true,
            ("BMDT", bmdt),
            ("MODL", EsmTestRecordBuilder.NullTermString(@"Armor\ImperialWatch\M\Cuirass.NIF")),
            ("DATA", data));

        var scanEntry = ArmorRecordScanner.Process(
            recordBytes,
            true,
            record,
            BethesdaGame.Oblivion);

        Assert.NotNull(scanEntry);
        Assert.Equal(0x04u, scanEntry.BipedFlags);
        Assert.Equal((ushort)1125, scanEntry.BaseArmorRating);
    }

    /// <summary>
    ///     Fallout 3 / New Vegas DNAM gives the rating in hundredths and New Vegas's threshold at offset 4, DATA the
    ///     health at offset 4, in either byte order. Fallout 3's ArmorCombat (3200, health 400) has a four-byte DNAM
    ///     and no threshold; New Vegas's BountyHunterDuster (threshold 6, health 150) has twelve bytes.
    /// </summary>
    [Theory]
    [InlineData(BethesdaGame.Fallout3, false, 4, (ushort)3200, 0f, 400)]
    [InlineData(BethesdaGame.FalloutNewVegas, false, 12, (ushort)0, 6f, 150)]
    [InlineData(BethesdaGame.FalloutNewVegas, true, 12, (ushort)0, 6f, 150)]
    [InlineData(BethesdaGame.FalloutNewVegas, false, 4, (ushort)500, 0f, 50)]
    internal void Process_FalloutArmor_ReadsRatingThresholdAndHealth(BethesdaGame game, bool bigEndian, int dnamLength,
        ushort rating, float threshold, int health)
    {
        var bmdt = new byte[8];
        var dnam = new byte[dnamLength];
        var data = new byte[12];
        if (bigEndian)
        {
            BinaryPrimitives.WriteUInt32BigEndian(bmdt, 4);
            BinaryPrimitives.WriteUInt16BigEndian(dnam, rating);
            BinaryPrimitives.WriteInt32BigEndian(data.AsSpan(4), health);
        }
        else
        {
            BinaryPrimitives.WriteUInt32LittleEndian(bmdt, 4);
            BinaryPrimitives.WriteUInt16LittleEndian(dnam, rating);
            BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(4), health);
        }

        if (dnamLength >= 8)
        {
            if (bigEndian)
            {
                BinaryPrimitives.WriteSingleBigEndian(dnam.AsSpan(4), threshold);
            }
            else
            {
                BinaryPrimitives.WriteSingleLittleEndian(dnam.AsSpan(4), threshold);
            }
        }

        var (recordBytes, record) = EsmTestRecordBuilder.BuildAnalyzerRecord(
            0x100,
            "ARMO",
            bigEndian,
            ("BMDT", bmdt),
            ("MODL", EsmTestRecordBuilder.NullTermString("m.nif")),
            ("DATA", data),
            ("DNAM", dnam));

        var scanEntry = ArmorRecordScanner.Process(recordBytes, bigEndian, record, game);

        Assert.NotNull(scanEntry);
        Assert.Equal(rating, scanEntry.BaseArmorRating);
        Assert.Equal(threshold, scanEntry.DamageThreshold);
        Assert.Equal(health, scanEntry.Health);
    }

    /// <summary>An Oblivion record's DNAM and its fourteen-byte DATA never fill the Fallout fields.</summary>
    [Fact]
    public void Process_OblivionArmor_LeavesFalloutThresholdAndHealthEmpty()
    {
        byte[] data =
        [
            0x65, 0x04, 0xC8, 0x00, 0x00, 0x00, 0x96, 0x00,
            0x00, 0x00, 0x00, 0x00, 0x00, 0x00
        ];
        var (recordBytes, record) = EsmTestRecordBuilder.BuildAnalyzerRecord(
            0x0018AE4C,
            "ARMO",
            false,
            ("BMDT", new byte[] { 0x04, 0x00, 0x00, 0x00 }),
            ("MODL", EsmTestRecordBuilder.NullTermString(@"Armor\ImperialWatch\M\Cuirass.NIF")),
            ("DATA", data),
            ("DNAM", new byte[] { 0x10, 0x00, 0x00, 0x00, 0x00, 0x00, 0xC0, 0x40 }));

        var scanEntry = ArmorRecordScanner.Process(recordBytes, false, record, BethesdaGame.Oblivion);

        Assert.NotNull(scanEntry);
        Assert.Equal((ushort)1125, scanEntry.BaseArmorRating);
        Assert.Equal(0f, scanEntry.DamageThreshold);
        Assert.Equal(0, scanEntry.Health);
    }

    /// <summary>Builds count-in-record-order payloads with literal little-endian entry fields.</summary>
    private static byte[] Alternates(bool bigEndian, params (string Name, uint Texture, int Index)[] entries)
    {
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream, Encoding.ASCII, leaveOpen: true);
        Span<byte> count = stackalloc byte[4];
        if (bigEndian)
        {
            BinaryPrimitives.WriteUInt32BigEndian(count, (uint)entries.Length);
        }
        else
        {
            BinaryPrimitives.WriteUInt32LittleEndian(count, (uint)entries.Length);
        }

        writer.Write(count);
        foreach (var entry in entries)
        {
            var name = Encoding.ASCII.GetBytes(entry.Name);
            writer.Write(name.Length);
            writer.Write(name);
            writer.Write(entry.Texture);
            writer.Write(entry.Index);
        }

        writer.Flush();
        return stream.ToArray();
    }
}