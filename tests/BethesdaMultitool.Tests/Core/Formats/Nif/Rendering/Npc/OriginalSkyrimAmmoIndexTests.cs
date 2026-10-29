using System.Buffers.Binary;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Runtime;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Appearance;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Npc;

public sealed class OriginalSkyrimAmmoIndexTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AnalyzedIndex_RetainsTheSelectedAmmoPayloadAndItsOriginalOffset(bool bigEndian)
    {
        var record = Ammo(bigEndian, 0x0101397F, "arrow.nif");
        byte[] bytes = [.. new byte[32], .. record];
        var descriptor = Descriptor(record, bigEndian, 0x0101397F, 32);
        var timings = new List<NpcAppearanceIndexBuildTiming>();

        var index = NpcAppearanceIndexBuilder.Build(new ByteArrayMemoryAccessor(bytes), bytes.Length,
            [descriptor], bigEndian, BethesdaGame.Skyrim, timings.Add,
            TestContext.Current.CancellationToken, isLocalized: false);

        var ammo = Assert.Contains(0x0101397Fu, index.Ammunition);
        Assert.Equal(0x0101397Fu, ammo.FormId);
        Assert.Equal("arrow.nif", ammo.ModelPath);
        Assert.Empty(ammo.PreparationIssues);
        Assert.Equal(32L, index.Owner(ammo.FormId, "AMMO").RecordOffset);
        Assert.Equal("MappedRecord", index.Owner(ammo.FormId, "AMMO").Status);
        var timing = Assert.Single(timings);
        Assert.Equal(1, timing.RecordsDecoded);
        Assert.Equal(descriptor.DataSize, timing.BytesRead);
    }

    [Theory]
    [InlineData(BethesdaGame.Oblivion)]
    [InlineData(BethesdaGame.Fallout3)]
    [InlineData(BethesdaGame.FalloutNewVegas)]
    public void AnalyzedIndex_DoesNotAdoptSkyrimAmmoSemanticsForOtherGames(BethesdaGame game)
    {
        var ammo = Ammo(false, 0x123, "arrow.nif");
        var setting = EsmTestRecordBuilder.BuildRecordBytes(0x456, "GMST", false,
            ("EDID", EsmTestRecordBuilder.NullTermString("iMaxArrowsInQuiver")), ("DATA", new byte[] { 20, 0, 0, 0 }));
        byte[] bytes = [.. ammo, .. setting];
        var timings = new List<NpcAppearanceIndexBuildTiming>();

        var index = NpcAppearanceIndexBuilder.Build(new ByteArrayMemoryAccessor(bytes), bytes.Length,
            [Descriptor(ammo, false, 0x123, 0), Descriptor(setting, false, 0x456, ammo.Length, "GMST")], false, game, timings.Add,
            TestContext.Current.CancellationToken, isLocalized: false);

        Assert.Empty(index.Ammunition);
        Assert.Empty(index.QuiverSettings);
        Assert.Empty(index.StoredOwners);
        Assert.Equal(0, Assert.Single(timings).RecordsDecoded);
    }

    [Fact]
    public void ByteBackedIndex_RecognizesSkyrimAmmoAndRetainsItsStoredOwner()
    {
        var hedr = new byte[12];
        BinaryPrimitives.WriteSingleLittleEndian(hedr, 1.7f);
        var header = EsmTestRecordBuilder.BuildRecordBytes(0, "TES4", false, ("HEDR", hedr));
        var ammoRecord = Ammo(false, 0x1397F, @"Weapons\Steel\SteelArrow.nif");
        var settingRecord = EsmTestRecordBuilder.BuildRecordBytes(0x100, "GMST", false,
            ("EDID", EsmTestRecordBuilder.NullTermString("iMaxArrowsInQuiver")), ("DATA", new byte[] { 20, 0, 0, 0 }));
        byte[] bytes = [.. header, .. ammoRecord, .. settingRecord];

        var index = NpcAppearanceIndexBuilder.Build(bytes, false,
            cancellationToken: TestContext.Current.CancellationToken, sourcePath: "Skyrim.esm");

        Assert.Equal(BethesdaGame.Skyrim, index.Game);
        var ammo = Assert.Contains(0x1397Fu, index.Ammunition);
        Assert.Equal(@"Weapons\Steel\SteelArrow.nif", ammo.ModelPath);
        Assert.Empty(ammo.PreparationIssues);
        Assert.Equal((long)header.Length, index.Owner(ammo.FormId, "AMMO").RecordOffset);
        Assert.Equal("StoredBytes", index.Owner(ammo.FormId, "AMMO").Status);
        var setting = Assert.Contains(0x100u, index.QuiverSettings);
        Assert.Equal(20, setting.MaximumArrows);
        Assert.Empty(setting.PreparationIssues);
        Assert.Equal((long)(header.Length + ammoRecord.Length), index.Owner(setting.FormId, "GMST").RecordOffset);
    }

    [Fact]
    public void AnalyzedIndex_KeepsUnreadableAmmoDistinctFromANonAmmoInventoryItem()
    {
        var bytes = Ammo(false, 0x123, "arrow.nif");
        var descriptor = Descriptor(bytes, false, 0x123, 0) with { DataSize = (uint)bytes.Length };

        var index = NpcAppearanceIndexBuilder.Build(new ByteArrayMemoryAccessor(bytes), bytes.Length,
            [descriptor], false, BethesdaGame.Skyrim,
            cancellationToken: TestContext.Current.CancellationToken, isLocalized: false);

        var ammo = Assert.Contains(0x123u, index.Ammunition);
        Assert.Null(ammo.ModelPath);
        Assert.Contains("unavailable", Assert.Single(ammo.PreparationIssues));
        Assert.Equal("MappedRecord", index.Owner(ammo.FormId, "AMMO").Status);
    }

    [Fact]
    public void AnalyzedIndex_PreservesAmbiguousOccurrenceOwnership()
    {
        var first = Ammo(false, 0x123, "first.nif");
        var second = Ammo(false, 0x123, "second.nif");
        byte[] bytes = [.. first, .. second];

        var index = NpcAppearanceIndexBuilder.Build(new ByteArrayMemoryAccessor(bytes), bytes.Length,
            [Descriptor(first, false, 0x123, 0), Descriptor(second, false, 0x123, first.Length)],
            false, BethesdaGame.Skyrim, cancellationToken: TestContext.Current.CancellationToken, isLocalized: false);

        var ammo = Assert.Contains(0x123u, index.Ammunition);
        Assert.Equal("second.nif", ammo.ModelPath);
        Assert.Equal("AmbiguousStoredOccurrence", index.Owner(ammo.FormId, "AMMO").Status);
        Assert.Null(index.Owner(ammo.FormId, "AMMO").RecordOffset);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AnalyzedIndex_RetainsAuthoredLimitAndItsSelectedOwner(bool unreadable)
    {
        var bytes = EsmTestRecordBuilder.BuildRecordBytes(0x100, "GMST", false,
            ("EDID", EsmTestRecordBuilder.NullTermString("iMaxArrowsInQuiver")), ("DATA", new byte[] { 21, 0, 0, 0 }));
        var descriptor = Descriptor(bytes, false, 0x100, 0, "GMST");
        if (unreadable) descriptor = descriptor with { DataSize = (uint)bytes.Length };

        var index = NpcAppearanceIndexBuilder.Build(new ByteArrayMemoryAccessor(bytes), bytes.Length,
            [descriptor], false, BethesdaGame.Skyrim,
            cancellationToken: TestContext.Current.CancellationToken, isLocalized: false);

        var setting = Assert.Contains(0x100u, index.QuiverSettings);
        Assert.Equal(0x100u, setting.FormId);
        Assert.Equal(unreadable ? (int?)null : 21, setting.MaximumArrows);
        Assert.NotEmpty(setting.PreparationIssues);
        Assert.Equal("MappedRecord", index.Owner(setting.FormId, "GMST").Status);
    }

    private static byte[] Ammo(bool bigEndian, uint formId, string path) =>
        EsmTestRecordBuilder.BuildRecordBytes(formId, "AMMO", bigEndian,
            ("EDID", EsmTestRecordBuilder.NullTermString("FixtureArrow")),
            ("MODL", EsmTestRecordBuilder.NullTermString(path)));

    private static DetectedMainRecord Descriptor(byte[] record, bool bigEndian, uint formId, long offset, string signature = "AMMO") =>
        new(signature, checked((uint)(record.Length - 24)), 0, formId, offset, bigEndian) { HeaderSize = 24 };
}
