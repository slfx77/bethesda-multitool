using System.Buffers.Binary;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Appearance;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Appearance.Scanning;
using BethesdaMultitool.Core.Formats.Nif.Rendering.NpcAssembly;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Npc;

/// <summary>Original ARMA weapon-adjustment inputs remain source-qualified through selected outfit resolution.</summary>
public sealed class OriginalSkyrimWeaponAdjustmentTests
{
    /// <summary>The original SteelCuirassAA bytes put 0.2 at offset eight, independently of the preceding flags.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ExactDnamRetainsOriginalOffsetAndEndian(bool bigEndian)
    {
        var dnam = Convert.FromHexString(bigEndian
            ? "05050202000000183e4ccccd"
            : "0505020200000018cdcc4c3e");
        var addon = Scan(bigEndian, dnam);

        Assert.Equal(0x3E4CCCCDu, BitConverter.SingleToUInt32Bits(addon.WeaponAdjustment!.Value));
        Assert.Empty(addon.WeaponAdjustmentIssues);
        Assert.Equal(5, addon.MalePriority);
        Assert.Equal(5, addon.FemalePriority);
        Assert.Equal(2, addon.MaleModelCount);
        Assert.Equal(2, addon.FemaleModelCount);
        Assert.True(addon.MaleWeightSlider);
        Assert.True(addon.FemaleWeightSlider);
    }

    /// <summary>Neither a partial legacy-looking field nor an oversized field establishes the exact original layout.</summary>
    [Theory]
    [InlineData(0)]
    [InlineData(4)]
    [InlineData(11)]
    [InlineData(13)]
    public void WrongExtentRetainsAnIssueInsteadOfZero(int length)
    {
        var dnam = new byte[length];
        Dnam(0x3E4CCCCD).AsSpan(0, Math.Min(length, 12)).CopyTo(dnam);
        var addon = Scan(false, dnam);

        Assert.Null(addon.WeaponAdjustment);
        Assert.Contains($"{length} bytes", Assert.Single(addon.WeaponAdjustmentIssues));
        Assert.Contains("exactly 12", addon.WeaponAdjustmentIssues[0]);
    }

    /// <summary>NaN payloads and both infinities retain their authored bits without entering later pose calculations.</summary>
    [Theory]
    [InlineData(false, 0x7FC01234u)]
    [InlineData(false, 0x7F800000u)]
    [InlineData(false, 0xFF800000u)]
    [InlineData(true, 0x7FC01234u)]
    [InlineData(true, 0x7F800000u)]
    [InlineData(true, 0xFF800000u)]
    public void NonfiniteInputRetainsExactFailureBits(bool bigEndian, uint bits)
    {
        var addon = Scan(bigEndian, Dnam(bits, bigEndian));

        Assert.Null(addon.WeaponAdjustment);
        var issue = Assert.Single(addon.WeaponAdjustmentIssues);
        Assert.Contains("nonfinite", issue);
        Assert.Contains($"0x{bits:X8}", issue);
    }

    /// <summary>An authored zero is distinct from absence; finite negative inputs are retained without clamping.</summary>
    [Theory]
    [InlineData(0x80000000u)]
    [InlineData(0xBE4CCCCDu)]
    public void FiniteInputPreservesItsBits(uint bits)
    {
        var addon = Scan(false, Dnam(bits));

        Assert.NotNull(addon.WeaponAdjustment);
        Assert.Equal(bits, BitConverter.SingleToUInt32Bits(addon.WeaponAdjustment.Value));
        Assert.Empty(addon.WeaponAdjustmentIssues);
    }

    /// <summary>Absence cannot acquire the engine default accidentally through a managed zero-initialized field.</summary>
    [Fact]
    public void MissingDnamRemainsUnresolved()
    {
        var addon = Scan(false);

        Assert.Null(addon.WeaponAdjustment);
        Assert.Contains("no DNAM", Assert.Single(addon.WeaponAdjustmentIssues));
    }

    /// <summary>Identical or conflicting duplicates and malformed neighbors cannot select either the first or last value.</summary>
    [Theory]
    [InlineData("same")]
    [InlineData("different")]
    [InlineData("short-first")]
    [InlineData("short-last")]
    public void DuplicateDnamNeverSelectsAValue(string variant)
    {
        var first = variant == "short-first" ? new byte[4] : Dnam(0x3E4CCCCD);
        var second = variant switch
        {
            "short-last" => new byte[11],
            "different" => Dnam(0x3F400000),
            _ => Dnam(0x3E4CCCCD)
        };
        var addon = Scan(false, first, second);

        Assert.Null(addon.WeaponAdjustment);
        Assert.Contains(addon.WeaponAdjustmentIssues, issue => issue.Contains("duplicate DNAM", StringComparison.Ordinal));
        Assert.Contains(addon.WeaponAdjustmentIssues, issue => issue.Contains("2 occurrences", StringComparison.Ordinal));
        Assert.Equal(variant.StartsWith("short-", StringComparison.Ordinal) ? 2 : 1, addon.WeaponAdjustmentIssues.Count);
    }

    /// <summary>Rebasing and actual skin/outfit selection carry the selected addon's evidence, never a sum of inventory candidates.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void RebaseAndSelectedOutfitRetainTheOriginalInput(bool duplicated)
    {
        var addon = duplicated ? Scan(false, Dnam(0x3E4CCCCD), Dnam(0x3F400000)) : Scan(false, Dnam(0x3E4CCCCD));
        var source = new NpcAppearanceIndex { Game = BethesdaGame.Skyrim };
        source.ArmorAddons[2] = addon;
        source.ArmorAddons[20] = Scan(false, Dnam(0x42C80000)); // Unselected inventory armor: 100, not 0.2.
        source.Armors[1] = new ArmoScanEntry { BipedFlags = 4, AddonFormIds = [2] };
        source.Armors[10] = new ArmoScanEntry { BipedFlags = 4, AddonFormIds = [20] };
        source.Outfits[4] = [1];
        source.Npcs[5] = new NpcScanEntry
        {
            RaceFormId = 3, SkinFormId = 1, DefaultOutfitFormId = 4, IsFemale = true,
            InventoryItems = [new InventoryItem(10, 1)]
        };
        var rebased = new NpcAppearanceIndex { Game = BethesdaGame.Skyrim };
        NpcAppearanceSelection.Append(rebased, source, id => id + 0x01000000);
        var selectedAddon = rebased.ArmorAddons[0x01000002];
        Assert.Equal(addon.WeaponAdjustment, selectedAddon.WeaponAdjustment);
        Assert.Same(addon.WeaponAdjustmentIssues, selectedAddon.WeaponAdjustmentIssues);
        Assert.Equal(0x01000003u, selectedAddon.RaceFormId);

        var issues = new List<string>();
        var npc = rebased.Npcs[0x01000005];
        var outfit = Assert.Single(SkyrimNpcSourceResolver.ResolveOutfit(rebased, npc, issues)!);
        var skin = Assert.Single(SkyrimNpcSourceResolver.ResolveSkin(rebased, npc, null, issues));
        foreach (var item in new[] { outfit, skin })
        {
            var armature = Assert.IsType<OriginalSkyrimArmature>(item.SkyrimArmature);
            Assert.Equal(0x01000001u, armature.ArmorFormId);
            Assert.Equal(0x01000002u, armature.AddonFormId);
            Assert.Equal(addon.WeaponAdjustment, armature.WeaponAdjustment);
            Assert.Same(addon.WeaponAdjustmentIssues, armature.WeaponAdjustmentIssues);
            Assert.True(armature.EffectiveFemale);
            Assert.Equal(@"meshes\armor\female.nif", item.MeshPath);
        }
        Assert.False(outfit.SkyrimArmature!.IsSkin);
        Assert.True(skin.SkyrimArmature!.IsSkin);
        Assert.Empty(issues); // This slice carries pose evidence without changing existing geometry admission.
    }

    /// <summary>Other games' DNAM bytes are not interpreted using the original Skyrim layout.</summary>
    [Fact]
    public void FalloutAddonDoesNotAcquireSkyrimAdjustmentEvidence()
    {
        var (bytes, record) = EsmTestRecordBuilder.BuildAnalyzerRecord(1, "ARMA", false,
            ("BMDT", new byte[] { 4, 0, 0, 0, 0, 0, 0, 0 }),
            ("MODL", EsmTestRecordBuilder.NullTermString("weapon.nif")), ("DNAM", Dnam(0x3E4CCCCD)));
        var addon = Assert.IsType<ArmaAddonScanEntry>(ArmorAddonRecordScanner.Process(bytes, false, record, BethesdaGame.FalloutNewVegas));

        Assert.Null(addon.WeaponAdjustment);
        Assert.Empty(addon.WeaponAdjustmentIssues);
    }

    /// <summary>A parser-truncated tail cannot make a preceding complete DNAM appear uniquely authored.</summary>
    [Theory]
    [InlineData(false, "payload")]
    [InlineData(true, "payload")]
    [InlineData(false, "header")]
    [InlineData(true, "header")]
    [InlineData(false, "extended")]
    [InlineData(true, "extended")]
    public void IncompleteSubrecordFramingRefusesAdjustmentWithoutChangingGeometry(bool bigEndian, string tail)
    {
        var fields = new List<(string, byte[])>
        {
            ("BOD2", bigEndian ? [0, 0, 0, 4] : [4, 0, 0, 0]),
            ("MOD2", EsmTestRecordBuilder.NullTermString("body.nif")),
            ("DNAM", Dnam(0x3E4CCCCD, bigEndian))
        };
        if (tail == "payload")
        {
            fields.Add(("DNAM", new byte[11]));
        }
        else if (tail == "extended")
        {
            fields.Add(("XXXX", bigEndian ? [0, 0, 0, 12] : [12, 0, 0, 0]));
        }
        var (bytes, record) = EsmTestRecordBuilder.BuildAnalyzerRecord(1, "ARMA", bigEndian, fields.ToArray());
        if (tail == "payload")
        {
            // The declared length is twelve, but only eleven bytes physically follow the second DNAM header.
            if (bigEndian) BinaryPrimitives.WriteUInt16BigEndian(bytes.AsSpan(bytes.Length - 13), 12);
            else BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(bytes.Length - 13), 12);
        }
        else if (tail == "header")
        {
            bytes = [.. bytes, .. (bigEndian ? new byte[] { 0x4D, 0x41, 0x4E, 0x44 } : [0x44, 0x4E, 0x41, 0x4D])];
            record = record with { DataSize = (uint)(bytes.Length - 24), TotalSize = (uint)bytes.Length };
            if (bigEndian) BinaryPrimitives.WriteUInt32BigEndian(bytes.AsSpan(4), record.DataSize);
            else BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(4), record.DataSize);
        }

        var addon = Assert.IsType<ArmaAddonScanEntry>(ArmorAddonRecordScanner.Process(bytes, bigEndian, record, BethesdaGame.Skyrim));

        Assert.Null(addon.WeaponAdjustment);
        Assert.Contains("framing is incomplete or malformed", Assert.Single(addon.WeaponAdjustmentIssues));
        Assert.Equal("body.nif", addon.MaleModelPath);
        Assert.Equal(4u, addon.BipedFlags);
        Assert.Equal(5, addon.MalePriority);
    }

    /// <summary>A valid extended-size field is fully covered and remains eligible for the exact twelve-byte layout.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void CompleteExtendedSubrecordRetainsTheValue(bool bigEndian)
    {
        var (bytes, record) = EsmTestRecordBuilder.BuildAnalyzerRecord(1, "ARMA", bigEndian,
            ("BOD2", bigEndian ? [0, 0, 0, 4] : [4, 0, 0, 0]),
            ("MOD2", EsmTestRecordBuilder.NullTermString("body.nif")),
            ("XXXX", bigEndian ? [0, 0, 0, 12] : [12, 0, 0, 0]), ("DNAM", Dnam(0x3E4CCCCD, bigEndian)));
        // XXXX supplies the length instead of the following short-length field.
        bytes[bytes.Length - 14] = 0;
        bytes[bytes.Length - 13] = 0;

        var addon = Assert.IsType<ArmaAddonScanEntry>(ArmorAddonRecordScanner.Process(bytes, bigEndian, record, BethesdaGame.Skyrim));

        Assert.Equal(0.2f, addon.WeaponAdjustment);
        Assert.Empty(addon.WeaponAdjustmentIssues);
    }

    /// <summary>Builds one original-layout ARMA through the production subrecord scanner, preserving supplied DNAM occurrences.</summary>
    private static ArmaAddonScanEntry Scan(bool bigEndian, params byte[][] dnam)
    {
        var slots = new byte[4];
        var race = new byte[4];
        if (bigEndian)
        {
            BinaryPrimitives.WriteUInt32BigEndian(slots, 4);
            BinaryPrimitives.WriteUInt32BigEndian(race, 3);
        }
        else
        {
            BinaryPrimitives.WriteUInt32LittleEndian(slots, 4);
            BinaryPrimitives.WriteUInt32LittleEndian(race, 3);
        }
        var fields = new List<(string, byte[])>
        {
            ("BOD2", slots), ("RNAM", race),
            ("MOD2", EsmTestRecordBuilder.NullTermString(@"armor\male.nif")),
            ("MOD3", EsmTestRecordBuilder.NullTermString(@"armor\female.nif"))
        };
        fields.AddRange(dnam.Select(data => ("DNAM", data)));
        var (bytes, record) = EsmTestRecordBuilder.BuildAnalyzerRecord(0x000179AE, "ARMA", bigEndian, fields.ToArray());
        return Assert.IsType<ArmaAddonScanEntry>(ArmorAddonRecordScanner.Process(bytes, bigEndian, record, BethesdaGame.Skyrim));
    }

    /// <summary>Authors a finite-layout field with decoy flag bytes and independently supplied IEEE-754 bits.</summary>
    private static byte[] Dnam(uint bits, bool bigEndian = false)
    {
        byte[] result = [5, 5, 1, 1, 0x12, 0x34, 0x56, 0x78, 0, 0, 0, 0];
        if (bigEndian)
        {
            BinaryPrimitives.WriteUInt32BigEndian(result.AsSpan(8), bits);
        }
        else
        {
            BinaryPrimitives.WriteUInt32LittleEndian(result.AsSpan(8), bits);
        }
        return result;
    }
}
